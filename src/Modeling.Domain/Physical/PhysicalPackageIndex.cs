using Modeling.Domain.Documents;

namespace Modeling.Domain.Physical;

/// <summary>索引 PDM 包和完整显示路径，并将早期文档中仅以路径标注的对象归入相应的父子层次。</summary>
public sealed class PhysicalPackageIndex
{
    private readonly Dictionary<string, PhysicalPackage> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PhysicalPackage> _byPath = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _paths = new(StringComparer.Ordinal);
    private readonly HashSet<string> _brokenAncestry = new(StringComparer.Ordinal);

    /// <summary>先索引真实包（包括空包），再补齐旧工作台保存的表或物理图纸路径；不会改动文档。</summary>
    public PhysicalPackageIndex(ModelDocument document)
    {
        foreach (var package in document.PhysicalPackages) _byId.TryAdd(package.Id, package);
        foreach (var package in _byId.Values)
        {
            var names = new Stack<string>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            PhysicalPackage? current = package;
            while (current is not null && visited.Add(current.Id))
            {
                names.Push(current.Name);
                current = GetById(current.ParentId);
            }
            if (current is not null) _brokenAncestry.Add(package.Id);
            var path = string.Join("/", names);
            _paths.Add(package.Id, path);
            _byPath.TryAdd(path, package);
        }
        foreach (var path in document.Tables.Where(t => GetById(t.PackageId) is null).Select(t => t.PackageName)
            .Concat(document.Diagrams.Where(d => d.Kind == Diagrams.DiagramKind.PhysicalEr && GetById(d.PackageId) is null).Select(d => d.PackageName)))
        {
            if (!string.IsNullOrWhiteSpace(path) && !_byPath.ContainsKey(path)) EnsurePath(path);
        }
    }

    /// <summary>所有真实包和从旧路径推断的包。</summary>
    public IEnumerable<PhysicalPackage> Packages => _byId.Values;

    /// <summary>按稳定标识查找归属，未指定或已不存在时返回空值。</summary>
    public PhysicalPackage? GetById(string? id) => id is null ? null : _byId.GetValueOrDefault(id);

    /// <summary>取得一个包的完整显示路径，根层对象没有路径。</summary>
    public string? GetPath(string? id) => id is null ? null : _paths.GetValueOrDefault(id);

    /// <summary>返回有效的上级包。旧文件里断开的所属引用和循环引用安全显示在根层。</summary>
    public PhysicalPackage? GetParent(PhysicalPackage package) => _brokenAncestry.Contains(package.Id) ? null : GetById(package.ParentId);

    /// <summary>优先使用精确的包标识。在表属性中手工修改路径后，使用用户新输入的位置。</summary>
    public PhysicalPackage? Resolve(string? id, string? path)
    {
        if (GetById(id) is { } package) return package;
        return string.IsNullOrWhiteSpace(path) ? null : _byPath.GetValueOrDefault(path.Trim().Trim('/'));
    }

    /// <summary>逐级补建旧数据的显示路径；虚拟标识在同一文档的刷新和撤销间保持稳定。</summary>
    private void EnsurePath(string path)
    {
        string prefix = "";
        PhysicalPackage? parent = null;
        foreach (var name in path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            prefix = parent is null ? name : prefix + "/" + name;
            if (!_byPath.TryGetValue(prefix, out var child))
            {
                string id = "path:" + prefix;
                while (_byId.ContainsKey(id)) id += "#";
                child = new(id, parent?.Id, name, name);
                _byPath.Add(prefix, child);
                _byId.Add(child.Id, child);
                _paths.Add(child.Id, prefix);
            }
            parent = child;
        }
        if (parent is not null) _byPath.TryAdd(path.Trim().Trim('/'), parent);
    }
}
