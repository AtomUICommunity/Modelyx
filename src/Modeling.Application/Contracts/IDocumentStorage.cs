using Modeling.Domain.Documents;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义本地文件系统的原子文档保存与读取契约（桌面端实现临时文件写入与原子替换）。
/// </summary>
public interface IDocumentStorage
{
    /// <summary>
    /// 从指定文件路径加载并解析模型文档。
    /// </summary>
    /// <param name="filePath">模型文件的绝对或相对路径。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>文档加载结果。</returns>
    Task<DocumentLoadResult> LoadFromFileAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// 将模型文档原子保存到指定文件路径（先写入同目录临时文件并校验通过后再替换目标文件）。
    /// </summary>
    /// <param name="filePath">目标保存路径。</param>
    /// <param name="document">待保存的模型文档。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task SaveToFileAtomicallyAsync(string filePath, ModelDocument document, CancellationToken cancellationToken = default);
}
