using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>在模型或所选物理包内新建子包；确认名称后才写入所属模型，取消不产生撤销记录。</summary>
    [RelayCommand]
    private void NewPhysicalPackage(BrowserTreeNodeViewModel? target)
    {
        target ??= SelectedBrowserTreeNode is { Category: "PhysicalPackage" } selected ? selected : null;
        var owner = ResolveTargetModelVm(target);
        if (owner != this)
        {
            Workspace.ActiveDocument = owner;
            owner.NewPhysicalPackage(target);
            return;
        }
        if ((!CanOpenDatabaseGeneration && target?.IsPhysicalPackage != true) || !TryBeginModelEdit("新建物理包")) return;
        string? parentId = target?.Category == "PhysicalPackage" ? target.ObjectId : null;
        var packages = new PhysicalPackageIndex(CurrentDocument);
        var names = packages.Packages.Where(p => p.ParentId == parentId).Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int number = 1;
        while (names.Contains($"新建包 {number}")) number++;
        _pendingRenameNode = new("NewPhysicalPackage", parentId ?? "", "");
        RenameDialogTitle = "新建物理包";
        RenameDialogText = $"新建包 {number}";
        RenameDialogError = "";
        IsRenameDialogOpen = true;
    }

    /// <summary>删除没有成员的包。检查文档真实归属以防搜索隐藏成员时误删，可用撤销恢复空包。</summary>
    private void DeleteEmptyPhysicalPackage(string id)
    {
        if (!TryBeginModelEdit("删除空包")) return;
        var doc = CurrentDocument;
        var index = new PhysicalPackageIndex(doc);
        if (index.GetById(id) is not { } package) return;
        if (index.Packages.Any(p => p.ParentId == id)
            || doc.Tables.Any(t => index.Resolve(t.PackageId, t.PackageName)?.Id == id)
            || doc.Diagrams.Any(d => d.Kind == DiagramKind.PhysicalEr && index.Resolve(d.PackageId, d.PackageName)?.Id == id)
            || doc.ForeignKeys.Any(f => f.PackageId == id) || doc.Domains.Any(d => d.PackageId == id))
        {
            StatusMessage = $"包“{package.Name}”仍有成员，请先移出或删除成员。";
            return;
        }
        _session.ExecuteEdit("删除空包", model => model.PhysicalPackages.RemoveAll(p => p.Id == id));
    }

    /// <summary>创建或重命名一个原生包；在同一条可撤销命令内同步所属表与图纸的完整路径。</summary>
    private bool SavePhysicalPackage(BrowserTreeNodeViewModel node, string name)
    {
        bool creating = node.Category == "NewPhysicalPackage";
        var index = new PhysicalPackageIndex(CurrentDocument);
        var original = creating ? null : index.GetById(node.ObjectId);
        string? parentId = creating ? (node.ObjectId.Length == 0 ? null : node.ObjectId) : original?.ParentId;
        if ((!creating && original is null) || (parentId is not null && index.GetById(parentId) is null))
        {
            RenameDialogError = "目标包已不存在。请重新选择所在位置。";
            return false;
        }
        var siblings = index.Packages.Where(p => p.ParentId == parentId && p.Id != original?.Id).ToList();
        if (siblings.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            RenameDialogError = "同一层级已有这个名称的包。";
            return false;
        }
        if (!TryBeginModelEdit(creating ? "新建物理包" : "重命名物理包")) return false;
        _session.ExecuteEdit(creating ? "新建物理包" : "重命名物理包", doc =>
        {
            // 将旧版仅存路径的归属落实为标识，再调整层级，避免改名后产生同名旧包。
            doc.PhysicalPackages = index.Packages.ToList();
            foreach (var table in doc.Tables) table.PackageId = index.Resolve(table.PackageId, table.PackageName)?.Id;
            var diagrams = doc.Diagrams.Where(d => d.Kind == DiagramKind.PhysicalEr).ToList();
            foreach (var diagram in diagrams) diagram.PackageId = index.Resolve(diagram.PackageId, diagram.PackageName)?.Id;
            if (original is null)
            {
                string code = name;
                for (int suffix = 2; siblings.Any(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase)); suffix++)
                    code = $"{name}_{suffix}";
                doc.PhysicalPackages.Add(new(Guid.NewGuid().ToString("N"), parentId, name, code));
            }
            else
            {
                int position = doc.PhysicalPackages.FindIndex(p => p.Id == original.Id);
                doc.PhysicalPackages[position] = original with { Name = name };
            }
            var updated = new PhysicalPackageIndex(doc);
            foreach (var table in doc.Tables) table.PackageName = updated.GetPath(table.PackageId);
            foreach (var diagram in diagrams) diagram.PackageName = updated.GetPath(diagram.PackageId);
        });
        return true;
    }
}
