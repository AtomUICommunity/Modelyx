using System.Text;
using Modeling.Application.Contracts;
using Modeling.Domain.Documents;

namespace Modeling.Persistence.Storage;

/// <summary>
/// 桌面端本地文件原子存储实现：写入同目录临时文件、回读反序列化校验通过后再原子替换目标文件，防止中断损坏旧文件。
/// </summary>
public sealed class AtomicFileDocumentStorage : IDocumentStorage
{
    private readonly IDocumentSerializer _serializer;

    /// <summary>
    /// 使用指定序列化器初始化本地原子存储适配器。
    /// </summary>
    /// <param name="serializer">模型 JSON 序列化器。</param>
    public AtomicFileDocumentStorage(IDocumentSerializer serializer)
    {
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
    }

    /// <summary>
    /// 从本地磁盘异步读取模型 JSON 文件并执行版本与引用完整性检查。
    /// </summary>
    /// <param name="filePath">模型文件路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>加载结果（含文档对象与诊断）。</returns>
    public async Task<DocumentLoadResult> LoadFromFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string content = await File.ReadAllTextAsync(filePath, Encoding.UTF8, cancellationToken);
        return _serializer.DeserializeFromJson(content);
    }

    /// <summary>
    /// 将模型文档安全原子地写入目标文件：先写同目录临时文件、验证 JSON 可正确回读，再原子覆盖目标路径。
    /// </summary>
    /// <param name="filePath">目标文件路径。</param>
    /// <param name="document">待保存的模型文档。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task SaveToFileAtomicallyAsync(
        string filePath,
        ModelDocument document,
        CancellationToken cancellationToken = default) =>
        await SaveCheckedAsync(filePath, document, null, cancellationToken);

    /// <summary>校验临时文件后再核对源文件内容，避免批量保存时覆盖其他窗口或外部工具的修改。</summary>
    /// <param name="filePath">本地 JSON 文件路径。</param>
    /// <param name="document">启动写入时的模型快照。</param>
    /// <param name="expectedContent">上次打开或写入的原始文本，传空表示未指定内容检查。</param>
    /// <param name="cancellationToken">写入和回读期间的取消信号。</param>
    /// <returns>实际写出的 JSON 文本，用于下次保存前比对。</returns>
    /// <exception cref="IOException">原文件已改变、被删除或写入失败。</exception>
    /// <exception cref="InvalidOperationException">临时文件未通过回读校验。</exception>
    public async Task<string> SaveCheckedAsync(string filePath, ModelDocument document, string? expectedContent,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(document);

        string fullPath = Path.GetFullPath(filePath);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = Path.Combine(
            directory ?? string.Empty,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            string json = _serializer.SerializeToJson(document);

            // 1. 写入同目录临时文件并刷新落盘
            await File.WriteAllTextAsync(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);

            // 2. 回读临时文件校验反序列化无误，避免写出损坏文件
            string writtenBack = await File.ReadAllTextAsync(tempPath, Encoding.UTF8, cancellationToken);
            DocumentLoadResult verification = _serializer.DeserializeFromJson(writtenBack);
            if (verification.Document is null)
            {
                throw new InvalidOperationException("临时文件回读校验失败，已中止覆盖原模型文件。");
            }

            // 核对原文而非重新序列化的结果，兼容不同缩进及旧版本模型。删除同样不能视为允许重建。
            if (expectedContent != null && !string.Equals(
                await File.ReadAllTextAsync(fullPath, cancellationToken), expectedContent, StringComparison.Ordinal))
                throw new IOException("原文件在打开后已被其它程序修改。请保留当前编辑，另存为副本或重新打开原文件。");

            // 3. 同卷原子替换目标文件
            File.Move(tempPath, fullPath, overwrite: true);
            return json;
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (IOException)
                {
                    // 清理临时文件失败不影响已完成的原文件保护或主异常抛出
                }
            }
        }
    }
}
