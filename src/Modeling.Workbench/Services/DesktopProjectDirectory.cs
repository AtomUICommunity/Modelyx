namespace Modeling.Workbench.Services;

/// <summary>以用户选中的本地目录为只读范围，保留根目录名并排除符号链接、联接点及隐藏文件。</summary>
public sealed class DesktopProjectDirectory : ISelectedProjectDirectory
{
    private readonly string _root;
    private readonly Dictionary<string, string> _files;

    /// <summary>只索引文件名；用户确认导入后才读取模型内容。</summary>
    public DesktopProjectDirectory(string directory)
    {
        _root = Path.GetFullPath(directory);
        var rootName = new DirectoryInfo(_root).Name;
        if (string.IsNullOrEmpty(rootName) || rootName.Contains(':') || rootName == "/")
            throw new IOException("请选择具体的工程文件夹。");
        var options = new EnumerationOptions { RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden };
        _files = Directory.EnumerateFiles(_root, "*", options).ToDictionary(
            path => rootName + "/" + Path.GetRelativePath(_root, path).Replace(Path.DirectorySeparatorChar, '/'), StringComparer.Ordinal);
        FilePaths = _files.Keys.Order(StringComparer.Ordinal).ToArray();
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> FilePaths { get; }

    /// <summary>取得索引中的工程路径，用于计算新成员的相对引用，不改变只读导入的保存方式。</summary>
    internal string ProjectSourcePath(string relativePath) => _files[relativePath];

    /// <inheritdoc/>
    public Task<string> ReadTextAsync(string relativePath)
    {
        if (!_files.TryGetValue(relativePath, out var file)) throw new IOException("文件不在已选工程目录内。");
        for (string? path = file; path != _root && path is not null; path = Path.GetDirectoryName(path))
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("工程路径已变为链接。");
        return File.ReadAllTextAsync(file);
    }

    /// <summary>释放此次目录选择的文件索引。</summary>
    public void Dispose() => _files.Clear();
}
