namespace Modeling.Workbench.Services;

/// <summary>将 PRJ 成员引用绑定到浏览器本次授予的文件路径。</summary>
internal sealed class ProjectDirectoryPaths(IEnumerable<string> paths)
{
    private readonly ILookup<string, string> _paths = paths.Distinct(StringComparer.Ordinal)
        .ToLookup(path => path, StringComparer.OrdinalIgnoreCase);

    /// <summary>在选中目录内定位工程成员；路径不匹配、越界或大小写匹配不唯一时返回空。</summary>
    /// <param name="projectPath">当前 PRJ 在所选目录下的路径，保留第一段目录名。</param>
    /// <param name="location">已解码的 PRJ 成员路径，使用正斜杠。</param>
    /// <returns>由选择器返回的原始文件路径。</returns>
    public string? ResolveMember(string projectPath, string location)
    {
        const string projectRoot = "%[PRJ_ROOT_DIR]%";
        if (location.StartsWith(projectRoot + "/", StringComparison.OrdinalIgnoreCase))
            location = location[(projectRoot.Length + 1)..];
        if (string.IsNullOrWhiteSpace(location) || location.Contains("%[", StringComparison.Ordinal)
            || location.Contains("://", StringComparison.Ordinal)) return null;

        var projectParts = projectPath.Split('/');
        if (projectParts.Length < 2) return null;
        if (location.StartsWith('/') || (location.Length > 2 && location[1] == ':' && location[2] == '/'))
        {
            // 浏览器不提供绝对路径。只能用绝对引用中明确出现的所选目录名定位，避免同名文件误配。
            var segments = location.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var matches = segments.Select((segment, index) => (segment, index))
                .Where(part => part.segment.Equals(projectParts[0], StringComparison.OrdinalIgnoreCase))
                .Select(part => Find([projectParts[0]], segments[(part.index + 1)..]))
                .OfType<string>().Distinct(StringComparer.Ordinal).Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        return location.Contains(':') ? null : Find(projectParts[..^1], location.Split('/'));
    }

    /// <summary>规范化目录内的成员路径并返回唯一匹配，精确大小写优先。</summary>
    /// <param name="baseParts">当前相对基目录，第一段是用户授权的根。</param>
    /// <param name="memberParts">相对于基目录的成员路径段。</param>
    /// <returns>已授权文件的实际路径。</returns>
    private string? Find(string[] baseParts, string[] memberParts)
    {
        var parts = new List<string>(baseParts);
        foreach (var segment in memberParts)
        {
            if (segment is "" or ".") continue;
            if (segment == "..")
            {
                if (parts.Count == 1) return null;
                parts.RemoveAt(parts.Count - 1);
            }
            else
            {
                parts.Add(segment);
            }
        }

        string candidate = string.Join('/', parts);
        var matches = _paths[candidate];
        return matches.FirstOrDefault(value => value.Equals(candidate, StringComparison.Ordinal))
            ?? (matches.Count() == 1 ? matches.First() : null);
    }
}
