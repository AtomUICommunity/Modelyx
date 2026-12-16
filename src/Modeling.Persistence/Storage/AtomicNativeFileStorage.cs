using System.Text;

namespace Modeling.Persistence.Storage;

/// <summary>原生模型就地保存，使用同目录临时文件，并拒绝覆盖打开后已被其它程序编辑的文件。</summary>
public static class AtomicNativeFileStorage
{
    /// <summary>保留目标文件，直到 UTF-8 临时文件写入完成且原路径内容仍与打开时一致。</summary>
    public static async Task ReplaceAsync(string path, string expected, string content)
    {
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(temporary, content, new UTF8Encoding(false));
            if (!string.Equals(await File.ReadAllTextAsync(path), expected, StringComparison.Ordinal))
                throw new IOException("原文件在打开后已被其它程序修改。请保留当前编辑，另存为副本或重新打开原文件。");
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
