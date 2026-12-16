using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

/// <summary>按物理包归属组织对象浏览器，包内的图纸、表、域与引用分别复用工作台已有的节点操作。</summary>
internal sealed class PhysicalPackageBrowser(PhysicalPackageIndex index, BrowserTreeNodeViewModel root, string keyword)
{
    private readonly Dictionary<string, BrowserTreeNodeViewModel> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<(string? Owner, string Badge), List<BrowserTreeNodeViewModel>> _members = [];

    /// <summary>判断当前搜索词是否命中对象的所属包名称、完整路径或源文件代码。</summary>
    public bool MatchesPackage(string? ownerId) => keyword.Length > 0 && index.GetById(ownerId) is { } package &&
        (index.GetPath(ownerId)!.Contains(keyword, StringComparison.OrdinalIgnoreCase) || package.Code.Contains(keyword, StringComparison.OrdinalIgnoreCase));

    /// <summary>按成员类型积累已通过搜索的对象，完成后统计每个作用域自身的数量。</summary>
    public void AddMember(string? ownerId, string badge, BrowserTreeNodeViewModel member)
    {
        var group = (index.GetById(ownerId)?.Id, badge);
        if (!_members.TryGetValue(group, out var list)) _members[group] = list = [];
        list.Add(member);
    }

    /// <summary>返回已挂载到正确父包的节点；过滤命中深层对象时同时创建可展开的祖先链。</summary>
    public BrowserTreeNodeViewModel Scope(string? id)
    {
        if (index.GetById(id) is not { } package) return root;
        if (_nodes.TryGetValue(package.Id, out var node)) return node;
        node = new("PhysicalPackage", package.Id, package.Name, package.Code == package.Name ? "" : package.Code, "PKG", "#D48806", isExpanded: keyword.Length > 0);
        _nodes.Add(package.Id, node);
        Scope(index.GetParent(package)?.Id).Children.Add(node);
        return node;
    }

    /// <summary>显示空包及每层包内的对象文件夹，各分组带有独立的稳定状态键。</summary>
    public void Complete()
    {
        foreach (var package in index.Packages)
            if (keyword.Length == 0 || MatchesPackage(package.Id)) Scope(package.Id);
        foreach (var (key, children) in _members)
        {
            var (title, color) = key.Badge switch
            {
                "PDM" => ("PDM 物理表", "#1677FF"),
                "DOM" => ("数据域", "#0891B2"),
                _ => ("外键引用", "#52C41A")
            };
            var folder = new BrowserTreeNodeViewModel("Folder", $"{key.Owner}|{key.Badge}", $"{title} ({children.Count})",
                "", key.Badge, color, isExpanded: keyword.Length > 0 || key.Badge == "PDM");
            foreach (var child in children) folder.Children.Add(child);
            Scope(key.Owner).Children.Add(folder);
        }
    }
}
