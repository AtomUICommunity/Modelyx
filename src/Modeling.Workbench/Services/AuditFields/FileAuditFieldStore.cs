namespace Modeling.Workbench.Services.AuditFields;

/// <summary>跨平台桌面字段库，按操作系统用户存储，并原子替换已完整写入的文件。</summary>
public sealed class FileAuditFieldStore : IAuditFieldStore
{
    private readonly string _path;

    /// <summary>指定独立的字段库文件，桌面宿主传入当前用户应用数据目录下的路径。</summary>
    public FileAuditFieldStore(string path) => _path = Path.GetFullPath(path);

    /// <inheritdoc />
    public async Task<string?> ReadAsync()
    {
        try
        {
            using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync();
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    /// <inheritdoc />
    public async Task<bool> TryWriteAsync(string? expected, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // 锁覆盖读取旧版本与替换文件的全过程。锁文件保留，进程退出时系统释放句柄。
        using var lease = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        if (!string.Equals(await ReadAsync(), expected, StringComparison.Ordinal)) return false;
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, content);
            File.Move(temporary, _path, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
