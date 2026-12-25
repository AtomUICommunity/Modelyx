using ModelContextProtocol;

namespace Modelyx.Mcp.Workspace;

/// <summary>在本次工具调用的项目目录中读取模型并发布新文件，统一处理路径与文件系统错误。</summary>
internal sealed class WorkspaceFiles
{
    private readonly string? _root;

    /// <summary>固定请求的文件范围，无本地目录时仍允许使用内存解析和编辑工具。</summary>
    /// <param name="root">项目目录绝对路径，未保存的本地项目可为空。</param>
    public WorkspaceFiles(string? root)
    {
        _root = root is not null && Path.IsPathFullyQualified(root) ? Path.GetFullPath(root) : null;
    }

    /// <summary>列出一级普通文件与目录，跳过符号链接、Windows 联接和其他重解析点。</summary>
    /// <param name="directory">相对目录。空字符串表示工作区根。</param>
    /// <param name="cancellationToken">取消目录枚举的请求令牌。</param>
    /// <returns>可重新传入工具的相对路径和目录标记，路径使用正斜杠。</returns>
    public IReadOnlyList<(string Path, bool IsDirectory)> List(string directory, CancellationToken cancellationToken)
    {
        try
        {
            string fullPath = Resolve(directory, allowRoot: true);
            var result = new List<(string Path, bool IsDirectory)>();
            foreach (FileSystemInfo entry in new DirectoryInfo(fullPath).EnumerateFileSystemInfos())
            {
                cancellationToken.ThrowIfCancellationRequested();
                const FileAttributes excluded = FileAttributes.ReparsePoint | FileAttributes.Device;
                if ((entry.Attributes & excluded) == 0)
                {
                    result.Add((Path.GetRelativePath(_root!, entry.FullName).Replace(Path.DirectorySeparatorChar, '/'),
                        (entry.Attributes & FileAttributes.Directory) != 0));
                }
            }

            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new McpException("无法列出指定目录。请检查目录是否存在且可读。");
        }
    }

    /// <summary>以工作台支持的文本格式读取文件，自动识别 UTF-8 或 UTF-16 BOM。</summary>
    /// <param name="path">工作区内的相对文件路径。</param>
    /// <param name="cancellationToken">取消文件读取的请求令牌。</param>
    /// <returns>文件文本。</returns>
    public async Task<string> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            string fullPath = Resolve(path);
            return await File.ReadAllTextAsync(fullPath, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new McpException("无法读取指定文件。请检查文件是否存在且可读。");
        }
    }

    /// <summary>将完整内容写到同目录临时文件，再使用不覆盖的移动操作发布结果。</summary>
    /// <param name="path">新文件的相对路径。父目录须已存在。</param>
    /// <param name="content">写入的 UTF-8 文本。</param>
    /// <param name="cancellationToken">发布前可取消写入的请求令牌。</param>
    public async Task WriteNewAsync(string path, string content, CancellationToken cancellationToken)
    {
        string? temporaryPath = null;
        try
        {
            string fullPath = Resolve(path, allowMissingLeaf: true);
            if (Path.Exists(fullPath))
            {
                throw new McpException("输出路径已存在，请指定一个新文件名。");
            }

            // 同目录移动使调用方在发布前看不到部分写入的目标，并由文件系统处理同名并发。
            string stagingPath = Path.Combine(Path.GetDirectoryName(fullPath)!, $".modelyx-{Guid.NewGuid():N}.tmp");
            await using (var stream = new FileStream(stagingPath, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, bufferSize: 4096, useAsync: true))
            {
                temporaryPath = stagingPath;
                await using var writer = new StreamWriter(stream);
                await writer.WriteAsync(content.AsMemory(), cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, fullPath, overwrite: false);
            temporaryPath = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new McpException("无法保存新文件。请确认父目录可写、目标路径不存在，然后重试。");
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 系统阻止清理时保留本次写入的原始错误或取消信息。
                }
            }
        }
    }

    /// <summary>逐级检查客户端路径，拒绝目录穿越及入口以下的符号链接或重解析点。</summary>
    /// <param name="relativePath">由客户端给出的工作区相对路径。</param>
    /// <param name="allowRoot">是否接受空路径或单独的点作为工作区根。</param>
    /// <param name="allowMissingLeaf">是否允许最后一级尚不存在，用于创建新文件。</param>
    /// <returns>可应用文件操作的绝对路径。</returns>
    /// <exception cref="McpException">路径非法，或路径分量指向链接等非普通文件系统条目。</exception>
    private string Resolve(string relativePath, bool allowRoot = false, bool allowMissingLeaf = false)
    {
        if (_root is null || !Directory.Exists(_root) || File.GetAttributes(_root).HasFlag(FileAttributes.ReparsePoint))
            throw new McpException("当前没有可用的本地项目目录。请打开或保存本地模型，或使用 workbench_model 访问内存模型。");

        if (allowRoot && relativePath is "" or ".")
        {
            return _root;
        }

        string[] segments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string current = _root;
        for (int index = 0; index < segments.Length; index++)
        {
            string segment = segments[index];
            if (segment is "" or "." or ".." || segment.Contains(':')
                || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || OperatingSystem.IsWindows() && (segment.EndsWith(' ') || segment.EndsWith('.')))
            {
                throw new McpException("请传入工作区相对路径，且路径中不能包含空分段、点或上级目录。");
            }

            current = Path.Combine(current, segment);
            try
            {
                FileAttributes attributes = File.GetAttributes(current);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                {
                    throw new McpException("工作区模型路径不能经过符号链接、重解析点或设备文件。");
                }
            }
            catch (FileNotFoundException) when (allowMissingLeaf && index == segments.Length - 1)
            {
                // 只允许输出文件本身尚未创建，所有父级仍需成功检查。
            }
        }

        return current;
    }
}
