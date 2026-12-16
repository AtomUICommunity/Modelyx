using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>定位打开模型在项目树中的唯一登记位置，优先采用用户直接打开的项目条目。</summary>
    /// <returns>以项目会话与条目标识为键的已打开模型节点来源。</returns>
    private Dictionary<(WorkbenchViewModel Project, string MemberId), WorkbenchViewModel> GetOpenProjectMembers()
    {
        var placements = new Dictionary<WorkbenchViewModel, (WorkbenchViewModel Project, string MemberId)>();
        var occupied = new HashSet<(WorkbenchViewModel, string)>();

        /// <summary>登记一个成员位置，阻止重复位置以及相互引用的 PRJ 形成树循环。</summary>
        /// <param name="member">待挂载的打开会话。</param>
        /// <param name="project">包含该条目的项目会话。</param>
        /// <param name="id">项目条目稳定标识。</param>
        void Place(WorkbenchViewModel member, WorkbenchViewModel project, string id)
        {
            if (placements.ContainsKey(member) || occupied.Contains((project, id))) return;
            var parent = project;
            while (parent != member && placements.TryGetValue(parent, out var next)) parent = next.Project;
            if (parent == member) return;
            placements.Add(member, (project, id));
            occupied.Add((project, id));
        }

        foreach (var (link, member) in Workspace.ProjectMemberSessions)
        {
            if (link.Project.CurrentDocument.ProjectDocuments.Any(item => item.Id == link.MemberId))
                Place(member, link.Project, link.MemberId);
        }

        // 从文件菜单打开的模型也能归位。只使用文件路径匹配，避免把同名 CDM/PDM 混在一起。
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var documentsByPath = Workspace.Documents.Where(doc => doc._nativePath is not null)
            .ToLookup(doc => doc._nativePath!, comparer);
        foreach (var project in Workspace.Documents.Where(doc => doc.CurrentDocument.Kind == ModelKind.Project && doc._nativePath is not null))
        {
            foreach (var item in project.CurrentDocument.ProjectDocuments)
            {
                if (occupied.Contains((project, item.Id)) || string.IsNullOrWhiteSpace(item.Location)) continue;
                string? path;
                try { path = ResolveMemberPath(project._nativePath!, ProjectMemberLocation(item)); }
                catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UriFormatException) { continue; }

                if (path != null && documentsByPath[path].FirstOrDefault() is { } member)
                    Place(member, project, item.Id);
            }
        }

        return placements.ToDictionary(entry => entry.Value, entry => entry.Key);
    }

    /// <summary>查找指定会话的模型行，并沿途展开有匹配子节点的祖先。</summary>
    /// <param name="branch">当前待搜索的对象树分支。</param>
    /// <returns>本会话的模型行。当前分支找不到时返回空。</returns>
    private BrowserTreeNodeViewModel? FindWorkspaceModelRow(BrowserTreeNodeViewModel branch)
    {
        if (branch.IsModelNode && branch.Owner == this && branch.BadgeText != "TGT") return branch;
        foreach (var child in branch.Children)
        {
            if (FindWorkspaceModelRow(child) is not { } found) continue;
            branch.IsExpanded = true;
            return found;
        }
        return null;
    }
}
