using Modeling.Persistence.Repository.Collaboration;

namespace Modeling.Workbench.ViewModels;

/// <summary>团队目录树中的文件夹或一个可签入的模型文件。</summary>
/// <param name="name">文件夹名或带版本的文件名。</param>
/// <param name="model">叶节点对应的模型摘要。</param>
public sealed class SharedDirectoryNode(string name, SharedModelSummary? model = null)
{
    /// <summary>树中显示的名称。</summary>
    public string Name { get; } = name;
    /// <summary>可打开的服务器模型，目录节点为空。</summary>
    public SharedModelSummary? Model { get; } = model;
    /// <summary>按共享相对路径组织的直接子项。</summary>
    public List<SharedDirectoryNode> Children { get; } = [];

    /// <summary>按模型标识恢复刷新前的树选择。</summary>
    internal static SharedDirectoryNode? Find(IEnumerable<SharedDirectoryNode> nodes, string id)
    {
        foreach (var node in nodes)
        {
            if (node.Model?.Id == id) return node;
            if (Find(node.Children, id) is { } child) return child;
        }
        return null;
    }

    /// <summary>仅在客户端构建层级视图，旧仓库中的无路径模型继续显示在根层。</summary>
    internal static List<SharedDirectoryNode> Build(IEnumerable<SharedModelSummary> models)
    {
        var root = new List<SharedDirectoryNode>();
        foreach (var file in models.OrderBy(m => m.RelativePath ?? m.Name, StringComparer.OrdinalIgnoreCase))
        {
            var children = root;
            var parts = file.RelativePath?.Split('/') ?? [file.Name];
            foreach (var segment in parts[..^1])
            {
                var folder = children.FirstOrDefault(n => n.Model is null && n.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
                if (folder is null) children.Add(folder = new(segment));
                children = folder.Children;
            }
            children.Add(new($"{parts[^1]} · v1.{file.Version}", file));
        }
        return root;
    }
}
