using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 原生风格工作区对象浏览器（<c>Workspace → 目录 → 多模型 → 图纸 / Data Items / Entities / Relationships / Inheritances / Target Models</c>）
/// 以及目录新建、模型/图纸/对象重命名（<c>F2</c> / 右键菜单）与跨模型快速切换。
/// </summary>
public sealed partial class WorkbenchViewModel
{
    private string? _pendingNewModelFolderId;
    private BrowserTreeNodeViewModel? _pendingRenameNode;

    /// <summary>获取左侧工作区对象浏览器完整多模型目录树（绑定到 Object Browser TreeView）。</summary>
    public ObservableCollection<BrowserTreeNodeViewModel> WorkspaceExplorerRoots => Workspace.ExplorerRoots;

    /// <summary>获取或设置重命名模态框是否打开。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsModelGenerationOrRenameOpen))] private bool _isRenameDialogOpen;

    /// <summary>获取或设置重命名模态框标题。</summary>
    [ObservableProperty] private string _renameDialogTitle = "重命名";

    /// <summary>获取或设置重命名输入框文本。</summary>
    [ObservableProperty] private string _renameDialogText = string.Empty;

    /// <summary>获取或设置重命名错误提示。</summary>
    [ObservableProperty] private string _renameDialogError = string.Empty;

    /// <summary>重建 完整工作区层级目录树（Workspace → 嵌套目录 → 全部已打开模型 → 图纸与对象分组）。</summary>
    public void RefreshWorkspaceExplorer()
    {
        if (Workspace.ActiveDocument is { } active && active != this)
        {
            active.RefreshWorkspaceExplorer();
            return;
        }
        string kw = SearchText?.Trim() ?? string.Empty;
        BrowserTreeNodeViewModel? selected = SelectedBrowserTreeNode;
        var priorExpansion = WorkspaceExplorerRoots
            .SelectMany(r => r.DescendantsAndSelf())
            .Where(n => n.Children.Count > 0)
            .ToLookup(n => (n.Owner, n.StateKey), n => n.IsExpanded);
        if (kw.Length > 0)
            Workspace.ExpansionBeforeSearch ??= priorExpansion.ToDictionary(group => group.Key, group => group.First());

        BrowserTreeNodeViewModel workspaceRoot = new(
            "WorkspaceRoot",
            "WORKSPACE_ROOT",
            "Workspace",
            $"{Workspace.Documents.Count} 模型",
            "WS",
            "#254E7A",
            isExpanded: true);
        var projectMembers = GetOpenProjectMembers();
        var linkedModels = projectMembers.Values.ToHashSet();

        // 1. 递归挂载顶层自定义目录及其子目录、归属模型
        foreach (WorkspaceFolderItem rootFolder in Workspace.Folders.Where(f => string.IsNullOrWhiteSpace(f.ParentFolderId)))
        {
            workspaceRoot.Children.Add(BuildWorkspaceFolderNode(rootFolder, kw, projectMembers, linkedModels));
        }

        // 2. 挂载未归入任何目录的模型文档
        foreach (WorkbenchViewModel docVm in Workspace.Documents)
        {
            if (!linkedModels.Contains(docVm) && string.IsNullOrWhiteSpace(Workspace.GetDocumentFolderId(docVm)))
            {
                workspaceRoot.Children.Add(BuildWorkspaceModelNode(docVm, kw, projectMembers));
            }
        }

        // 恢复已有的展开状态
        BrowserTreeNodeViewModel? restored = null;
        foreach (BrowserTreeNodeViewModel node in workspaceRoot.DescendantsAndSelf())
        {
            var key = (node.Owner, node.StateKey);
            if (kw.Length > 0 && node.Children.Count > 0) node.IsExpanded = true;
            else if (Workspace.ExpansionBeforeSearch?.TryGetValue(key, out var expanded) == true) node.IsExpanded = expanded;
            else if (priorExpansion.Contains(key)) node.IsExpanded = priorExpansion[key].First();
            if (selected is not null && key == (selected.Owner, selected.StateKey) && node.BadgeText == selected.BadgeText)
                restored = node;
        }
        if (kw.Length == 0) Workspace.ExpansionBeforeSearch = null;

        // 一次替换整树；恢复选择时不能再次触发跨文档导航或弹出检查器。
        bool suppressed = _suppressSelectionSideEffects;
        _suppressSelectionSideEffects = true;
        try
        {
            if (WorkspaceExplorerRoots.Count == 0) WorkspaceExplorerRoots.Add(workspaceRoot);
            else WorkspaceExplorerRoots[0] = workspaceRoot;
            SelectedBrowserTreeNode = restored;
        }
        finally
        {
            _suppressSelectionSideEffects = suppressed;
        }
    }

    /// <summary>页签激活时将选中行定位到该会话在工作区内的模型节点。</summary>
    internal void SelectWorkspaceModelRow() => SelectedBrowserTreeNode = WorkspaceExplorerRoots
        .Select(FindWorkspaceModelRow)
        .FirstOrDefault(node => node is not null);

    /// <summary>递归构造工作区目录树节点（支持类似 MSDB → NEW 的多级目录）。</summary>
    /// <param name="folder">工作区自定义目录。</param>
    /// <param name="kw">当前对象树搜索词。</param>
    /// <param name="projectMembers">本次投影已经分配给 PRJ 条目的打开会话。</param>
    /// <param name="linkedModels">用于从工作区目录中排除已在项目内展示的模型会话。</param>
    /// <returns>包含下级自定义目录和模型的可展开节点。</returns>
    private BrowserTreeNodeViewModel BuildWorkspaceFolderNode(WorkspaceFolderItem folder, string kw,
        Dictionary<(WorkbenchViewModel Project, string MemberId), WorkbenchViewModel> projectMembers, HashSet<WorkbenchViewModel> linkedModels)
    {
        int modelCount = Workspace.Documents.Count(d => !linkedModels.Contains(d)
            && string.Equals(Workspace.GetDocumentFolderId(d), folder.Id, StringComparison.Ordinal));
        BrowserTreeNodeViewModel node = new(
            "WorkspaceFolder",
            folder.Id,
            folder.Name,
            modelCount > 0 ? $"{modelCount} 模型" : string.Empty,
            "DIR",
            "#D97706",
            isExpanded: folder.IsExpanded);

        foreach (WorkspaceFolderItem childFolder in Workspace.Folders.Where(f => string.Equals(f.ParentFolderId, folder.Id, StringComparison.Ordinal)))
        {
            node.Children.Add(BuildWorkspaceFolderNode(childFolder, kw, projectMembers, linkedModels));
        }

        foreach (WorkbenchViewModel docVm in Workspace.Documents)
        {
            if (!linkedModels.Contains(docVm) && string.Equals(Workspace.GetDocumentFolderId(docVm), folder.Id, StringComparison.Ordinal))
            {
                node.Children.Add(BuildWorkspaceModelNode(docVm, kw, projectMembers));
            }
        }

        return node;
    }

    /// <summary>构造单个模型在工作区对象树中的完整结构（图纸直列 + Data Items / Entities / Tables / Relationships / Inheritances / Target Models）。</summary>
    /// <param name="docVm">节点代表的打开模型会话。</param>
    /// <param name="kw">当前对象树搜索词。</param>
    /// <param name="projectMembers">需要在 PRJ 文件引用处展开的打开模型会话。</param>
    /// <returns>可切换到打开模型并浏览其图纸和对象的节点。</returns>
    private BrowserTreeNodeViewModel BuildWorkspaceModelNode(WorkbenchViewModel docVm, string kw,
        Dictionary<(WorkbenchViewModel Project, string MemberId), WorkbenchViewModel> projectMembers)
    {
        ModelDocument doc = docVm.CurrentDocument;
        bool isActive = ReferenceEquals(docVm, Workspace.ActiveDocument);
        (string badge, string color) = doc.Kind switch
        {
            ModelKind.Conceptual => ("CDM", "#0E7490"),
            ModelKind.Logical => ("LDM", "#047857"),
            ModelKind.BusinessProcess => ("BPM", "#B45309"),
            ModelKind.ObjectOriented => ("OOM", "#4F46E5"),
            ModelKind.Project => ("PRJ", "#475569"),
            ModelKind.Requirements => ("RQM", "#BE185D"),
            ModelKind.XmlSchema => ("XSM", "#7C3AED"),
            ModelKind.EnterpriseArchitecture => ("EAM", "#1D4ED8"),
            ModelKind.DataMovement => ("DMM", "#0F766E"),
            _ => ("PDM", "#254E7A")
        };

        if (docVm.DocumentBadge == "工程") (badge, color) = ("工程", "#475569");
        string subtitle = badge == "PDM" ? $"{doc.TargetDialect}" : string.Empty;
        BrowserTreeNodeViewModel modelNode = new(
            "Model",
            doc.Id,
            docVm.DocumentTabTitle,
            subtitle,
            badge,
            color,
            isExpanded: isActive);

        // A. 图纸直接列于模型下（还原 经典视图，例如 01组织管理、02用户&权限）
        foreach (Diagram diag in doc.Diagrams)
        {
            if (diag.Kind == DiagramKind.PhysicalEr && (!string.IsNullOrWhiteSpace(diag.PackageName) || doc.PhysicalPackages.Any(p => p.Id == diag.PackageId))) continue;
            if (!MatchesKeyword(kw, diag.Name, diag.Kind.ToString(), doc.DisplayName)) continue;
            modelNode.Children.Add(new BrowserTreeNodeViewModel(
                "ModelDiagram",
                $"{doc.Id}|{diag.Id}",
                diag.Name,
                $"{diag.TotalNodeCount}",
                DiagramBadge(diag.Kind),
                color));
        }

        // 每个已打开模型从自己的文档生成分支，即使当前画布显示的是其他模型。
        if (doc.DataItems.Count > 0)
        {
            BrowserTreeNodeViewModel dataItemsFolder = new("Folder", string.Empty, $"Data Items ({doc.DataItems.Count})", string.Empty, "DI", "#0891B2");
            foreach (DataItem item in doc.DataItems)
            {
                if (MatchesKeyword(kw, item.DisplayName, item.Code))
                {
                    dataItemsFolder.Children.Add(new BrowserTreeNodeViewModel("DataItem", item.Id, item.DisplayName, item.Code, "DI", "#0891B2"));
                }
            }
            if (dataItemsFolder.Children.Count > 0) modelNode.Children.Add(dataItemsFolder);
        }

        // 本地树未受其他搜索条件过滤时直接复用对象节点，避免每次编辑都投影全部打开的模型。
        var content = string.Equals(docVm.SearchText?.Trim() ?? string.Empty, kw, StringComparison.Ordinal)
            && docVm.BrowserTreeRoots.Count > 0 ? docVm.BrowserTreeRoots[0] : BuildBrowserModelRoot(doc, kw);
        var memberGroup = new BrowserTreeNodeViewModel("Folder", "", "项目文档", "", "PRJ", isExpanded: true);
        AddProjectMembers(memberGroup, doc, kw, item =>
        {
            if (!projectMembers.TryGetValue((docVm, item.Id), out var member)) return null;
            var opened = BuildWorkspaceModelNode(member, kw, projectMembers);
            if (!MatchesKeyword(kw, item.Name, item.Location, member.DocumentDisplayName)
                && opened.Children.Count == 0 && !item.FolderPath.Any(folder => MatchesKeyword(kw, folder))) return null;
            opened.ProjectOwner = docVm;
            opened.ProjectMemberId = item.Id;
            return opened;
        });
        foreach (BrowserTreeNodeViewModel folder in content.Children)
        {
            if (folder is { Category: "Folder", BadgeText: "PRJ" }) continue;
            if (folder.BadgeText == "REL" && memberGroup.Children.Count > 0 && !modelNode.Children.Contains(memberGroup))
                modelNode.Children.Add(memberGroup);
            if (folder.BadgeText != "DIAG") modelNode.Children.Add(folder);
        }
        if (memberGroup.Children.Count > 0 && !modelNode.Children.Contains(memberGroup)) modelNode.Children.Add(memberGroup);

        // 单独显式列出 Inheritances（继承关系）目录。
        int inhCount = doc.ConceptualInheritances.Count + doc.LogicalInheritances.Count;
        if (inhCount > 0)
        {
            BrowserTreeNodeViewModel inhFolder = new("Folder", string.Empty, $"Inheritances ({inhCount})", string.Empty, "ISA", "#D97706", isExpanded: !string.IsNullOrWhiteSpace(kw));
            foreach (ConceptualInheritance ci in doc.ConceptualInheritances)
            {
                string parent = doc.FindConceptualEntity(ci.ParentEntityId)?.DisplayName ?? ci.ParentEntityId;
                string children = string.Join("、", ci.ChildEntityIds.Select(cid => doc.FindConceptualEntity(cid)?.DisplayName ?? cid));
                if (MatchesKeyword(kw, ci.Name, parent, children))
                {
                    inhFolder.Children.Add(new BrowserTreeNodeViewModel("ModelRelation", ci.Id, ci.Name, $"{children} → {parent}", "ISA", "#D97706"));
                }
            }

            foreach (LogicalInheritance li in doc.LogicalInheritances)
            {
                string parent = doc.FindLogicalEntity(li.ParentEntityId)?.DisplayName ?? li.ParentEntityId;
                string children = string.Join("、", li.ChildEntityIds.Select(cid => doc.FindLogicalEntity(cid)?.DisplayName ?? cid));
                if (MatchesKeyword(kw, li.Name, parent, children))
                {
                    inhFolder.Children.Add(new BrowserTreeNodeViewModel("ModelRelation", li.Id, li.Name, $"{children} → {parent}", "ISA", "#047857"));
                }
            }

            if (inhFolder.Children.Count > 0) modelNode.Children.Add(inhFolder);
        }

        // C. Target Models（已生成目标模型溯源目录，点击可一键跳转至目标 PDM/LDM/OOM 模型！）
        IReadOnlyList<WorkbenchViewModel> targets = Workspace.GetTargetModels(docVm);
        if (targets.Count > 0)
        {
            BrowserTreeNodeViewModel targetFolder = new("Folder", string.Empty, $"Target Models ({targets.Count})", string.Empty, "TGT", "#255794", isExpanded: true);
            foreach (WorkbenchViewModel tgt in targets)
            {
                targetFolder.Children.Add(new BrowserTreeNodeViewModel("Model", tgt.CurrentDocument.Id, tgt.DocumentDisplayName, tgt.CurrentDocument.Kind.ToString(), "TGT", "#255794") { Owner = tgt });
            }
            modelNode.Children.Add(targetFolder);
        }

        foreach (var node in modelNode.DescendantsAndSelf()) node.Owner ??= docVm;
        return modelNode;
    }

    /// <summary>在 Workspace 根目录或指定目录下新建工作区目录。</summary>
    /// <param name="targetNode">右键或选中的父节点（可为空）。</param>
    [RelayCommand]
    private void CreateWorkspaceFolder(BrowserTreeNodeViewModel? targetNode)
    {
        BrowserTreeNodeViewModel? node = targetNode ?? SelectedBrowserTreeNode;
        string? parentFolderId = node?.Category == "WorkspaceFolder" ? node.ObjectId : null;
        WorkspaceFolderItem created = Workspace.CreateFolder("新建目录", parentFolderId);
        StatusMessage = $"已创建工作区目录「{created.Name}」，可右键或按 F2 重命名。";
    }

    /// <summary>在选中的目录中直接弹出「新建模型」向导（新建后自动归入该目录）。</summary>
    /// <param name="targetNode">选中的目录节点。</param>
    [RelayCommand]
    private void NewModelInFolder(BrowserTreeNodeViewModel? targetNode)
    {
        BrowserTreeNodeViewModel? node = targetNode ?? SelectedBrowserTreeNode;
        _pendingNewModelFolderId = node?.Category == "WorkspaceFolder"
            ? node.ObjectId
            : node?.Category == "Model"
                ? Workspace.GetDocumentFolderId(ResolveTargetModelVm(node))
                : null;
        ShowNewModel();
    }

    /// <summary>为选中的模型或当前活动模型快速新增一张匹配模型类型的图纸。</summary>
    /// <param name="targetNode">可选模型节点。</param>
    [RelayCommand]
    private void AddDiagramForModel(BrowserTreeNodeViewModel? targetNode)
    {
        WorkbenchViewModel targetVm = ResolveTargetModelVm(targetNode);
        if (!ReferenceEquals(targetVm, this))
        {
            Workspace.ActiveDocument = targetVm;
        }

        switch (targetVm.CurrentDocument.Kind)
        {
            case ModelKind.Conceptual: targetVm.AddCdmDiagramCommand.Execute(null); break;
            case ModelKind.Logical: targetVm.AddLdmDiagramCommand.Execute(null); break;
            case ModelKind.BusinessProcess: targetVm.AddBpmDiagramCommand.Execute(null); break;
            case ModelKind.ObjectOriented: targetVm.AddOomDiagramCommand.Execute(null); break;
            case ModelKind.XmlSchema: targetVm.AddXmlSchemaDiagramCommand.Execute(null); break;
            case ModelKind.EnterpriseArchitecture: targetVm.AddEamDiagramCommand.Execute(null); break;
            case ModelKind.DataMovement: targetVm.AddDmmDiagramCommand.Execute(null); break;
            default: targetVm.AddDiagramCommand.Execute(null); break;
        }

        Workspace.NotifyStructureChanged();
    }

    /// <summary>打开重命名弹窗（支持 F2 或右键菜单，覆盖目录、模型、图纸、物理表、概念实体与逻辑实体）。</summary>
    /// <param name="targetNode">要重命名的对象树节点。</param>
    [RelayCommand]
    private void OpenRenameBrowserNode(BrowserTreeNodeViewModel? targetNode)
    {
        BrowserTreeNodeViewModel? node = targetNode ?? SelectedBrowserTreeNode;
        if (node is null || !node.CanRename)
        {
            return;
        }

        if (node.Owner is { } owner && owner != this)
        {
            Workspace.ActiveDocument = owner;
            owner.OpenRenameBrowserNode(node);
            return;
        }
        _pendingRenameNode = node;
        RenameDialogError = string.Empty;
        switch (node.Category)
        {
            case "WorkspaceFolder":
                RenameDialogTitle = "重命名工作区目录";
                RenameDialogText = node.Title;
                break;
            case "Model":
                WorkbenchViewModel modelVm = ResolveTargetModelVm(node);
                RenameDialogTitle = "重命名模型";
                RenameDialogText = modelVm.DocumentDisplayName;
                break;
            case "Diagram":
            case "ModelDiagram":
                (WorkbenchViewModel dVm, string diagId) = ResolveDiagramNode(node);
                RenameDialogTitle = "重命名图纸";
                RenameDialogText = dVm.CurrentDocument.FindDiagram(diagId)?.Name ?? node.Title;
                break;
            case "Table":
                RenameDialogTitle = "重命名物理表";
                RenameDialogText = CurrentDocument.FindTable(node.ObjectId)?.DisplayName ?? node.Title;
                break;
            case "PhysicalPackage":
                RenameDialogTitle = "重命名物理包";
                RenameDialogText = node.Title;
                break;
            case "CdmEntity":
                RenameDialogTitle = "重命名概念实体";
                RenameDialogText = CurrentDocument.FindConceptualEntity(node.ObjectId)?.DisplayName ?? node.Title;
                break;
            case "LogicalEntity":
                RenameDialogTitle = "重命名逻辑实体";
                RenameDialogText = CurrentDocument.FindLogicalEntity(node.ObjectId)?.DisplayName ?? node.Title;
                break;
            default:
                return;
        }

        IsRenameDialogOpen = true;
    }

    /// <summary>确认执行重命名操作并同步更新工作区对象树、标签页与画布。</summary>
    [RelayCommand]
    private void ConfirmRenameDialog()
    {
        string trimmed = (RenameDialogText ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            RenameDialogError = "名称不能为空。";
            return;
        }

        BrowserTreeNodeViewModel? node = _pendingRenameNode;
        if (node is null)
        {
            IsRenameDialogOpen = false;
            return;
        }

        switch (node.Category)
        {
            case "NewPhysicalPackage":
            case "PhysicalPackage":
                if (!SavePhysicalPackage(node, trimmed)) return;
                break;
            case "WorkspaceFolder":
                Workspace.RenameFolder(node.ObjectId, trimmed);
                StatusMessage = $"已重命名目录为「{trimmed}」。";
                break;

            case "Model":
                ResolveTargetModelVm(node).RenameCurrentModel(trimmed);
                break;

            case "Diagram":
            case "ModelDiagram":
                (WorkbenchViewModel dVm, string diagId) = ResolveDiagramNode(node);
                dVm.RenameDiagramById(diagId, trimmed);
                break;

            case "Table":
                _session.ExecuteEdit("重命名物理表", doc =>
                {
                    if (doc.FindTable(node.ObjectId) is { } t) t.DisplayName = trimmed;
                });
                StatusMessage = $"已重命名物理表为「{trimmed}」。";
                break;

            case "CdmEntity":
                _session.ExecuteEdit("重命名概念实体", doc =>
                {
                    if (doc.FindConceptualEntity(node.ObjectId) is { } e) e.DisplayName = trimmed;
                });
                StatusMessage = $"已重命名概念实体为「{trimmed}」。";
                break;

            case "LogicalEntity":
                _session.ExecuteEdit("重命名逻辑实体", doc =>
                {
                    if (doc.FindLogicalEntity(node.ObjectId) is { } e) e.DisplayName = trimmed;
                });
                StatusMessage = $"已重命名逻辑实体为「{trimmed}」。";
                break;
        }

        IsRenameDialogOpen = false;
        _pendingRenameNode = null;
        Workspace.NotifyStructureChanged();
    }

    /// <summary>取消重命名弹窗。</summary>
    [RelayCommand]
    private void CancelRenameDialog()
    {
        IsRenameDialogOpen = false;
        _pendingRenameNode = null;
    }

    /// <summary>打开当前活动模型的重命名弹窗（供模型标签右键菜单调用）。</summary>
    [RelayCommand]
    private void RenameActiveModel()
    {
        BrowserTreeNodeViewModel modelNode = new("Model", CurrentDocument.Id, DocumentDisplayName);
        OpenRenameBrowserNode(modelNode);
    }

    /// <summary>原地克隆画布上当前选中的物理表、概念实体或逻辑实体（对应 Ctrl+D 快捷复制）。</summary>
    [RelayCommand]
    private void DuplicateSelectedSymbol()
    {
        if (!TryBeginModelEdit("复制图元")) return;
        if (string.IsNullOrWhiteSpace(ActiveDiagramId) || string.IsNullOrWhiteSpace(SelectedSymbolId))
        {
            StatusMessage = "请先在画布中选中一个物理表或实体后再复制。";
            return;
        }

        string? duplicatedId = _session.DuplicateSymbolOnDiagram(ActiveDiagramId, SelectedSymbolId);
        if (duplicatedId is not null)
        {
            SelectSymbol(duplicatedId);
            StatusMessage = "已克隆选中对象的独立副本（含新唯一代码与偏移坐标，可单步撤销）。";
        }
        else
        {
            StatusMessage = "当前选中图元暂不支持直接克隆。";
        }
    }

    /// <summary>重命名当前模型文档并刷新标签标题、CAD 标题框与工作区目录树（支持撤销）。</summary>
    /// <param name="newName">新的模型显示名称。</param>
    public void RenameCurrentModel(string newName)
    {
        string trimmed = (newName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;
        if (!TryBeginModelEdit("重命名模型")) return;

        _session.ExecuteEdit("重命名模型", doc => doc.DisplayName = trimmed);
        OnPropertyChanged(nameof(DocumentTabTitle));
        OnPropertyChanged(nameof(CanvasTitleBlockText));
        Workspace.NotifyStructureChanged();
        StatusMessage = $"已将模型重命名为「{trimmed}」。";
    }

    /// <summary>按图纸标识重命名指定图纸（支持撤销）。</summary>
    /// <param name="diagramId">图纸标识。</param>
    /// <param name="newName">新图纸名称。</param>
    public void RenameDiagramById(string diagramId, string newName)
    {
        string trimmed = (newName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed)) return;
        if (!TryBeginModelEdit("重命名图纸")) return;

        _session.RenameDiagram(diagramId, trimmed);
        OnPropertyChanged(nameof(CanvasTitleBlockText));
        Workspace.NotifyStructureChanged();
        StatusMessage = $"已将图纸重命名为「{trimmed}」。";
    }

    /// <summary>删除选中的工作区目录或图纸。</summary>
    /// <param name="targetNode">选中的树节点。</param>
    [RelayCommand]
    private void DeleteBrowserNode(BrowserTreeNodeViewModel? targetNode)
    {
        BrowserTreeNodeViewModel? node = targetNode ?? SelectedBrowserTreeNode;
        if (node is null) return;
        if (node.Owner is { } owner && owner != this)
        {
            Workspace.ActiveDocument = owner;
            owner.DeleteBrowserNode(node);
            return;
        }

        if (node.IsPhysicalPackage) DeleteEmptyPhysicalPackage(node.ObjectId);
        else if (node.Category == "Table" && node.BadgeText == "TBL")
        {
            if (CurrentDocument.FindTable(node.ObjectId) is null) return;
            FocusTable(node.ObjectId);
            IsInspectorVisible = true;
            RequestDeleteSelectedTable();
        }
        else if (node.Category == "WorkspaceFolder")
        {
            Workspace.DeleteFolder(node.ObjectId);
            StatusMessage = $"已删除目录「{node.Title}」（下属模型已安全保留在工作区中）。";
        }
        else if (node.Category is "Diagram" or "ModelDiagram")
        {
            (WorkbenchViewModel dVm, string diagId) = ResolveDiagramNode(node);
            if (!ReferenceEquals(dVm, this)) Workspace.ActiveDocument = dVm;
            dVm.SwitchToDiagram(diagId);
            dVm.DeleteActiveDiagramCommand.Execute(null);
            Workspace.NotifyStructureChanged();
        }
        else if (node.Category == "Model")
        {
            WorkbenchViewModel targetVm = ResolveTargetModelVm(node);
            if (!ReferenceEquals(targetVm, this)) Workspace.ActiveDocument = targetVm;
            targetVm.CloseModelCommand.Execute(null);
        }
    }

    /// <summary>处理工作区树节点点击（跨模型切换与图纸直达）。</summary>
    /// <param name="node">点击的节点。</param>
    /// <returns>若已作为工作区级节点处理则返回 <c>true</c>。</returns>
    private bool HandleWorkspaceBrowserNodeSelection(BrowserTreeNodeViewModel node)
    {
        if (node.Category == "Model")
        {
            WorkbenchViewModel? target = ResolveTargetModelVm(node);
            if (target is not null && !ReferenceEquals(target, Workspace.ActiveDocument))
            {
                Workspace.ActiveDocument = target;
            }
            return true;
        }

        if (node.Category == "ModelDiagram")
        {
            var (target, diagramId) = ResolveDiagramNode(node);
            Workspace.ActiveDocument = target;
            if (target != this) target.SelectedBrowserTreeNode = node;
            else target.SwitchToDiagram(diagramId);
            return true;
        }

        if (node.Owner is { } owner && owner != this)
        {
            Workspace.ActiveDocument = owner;
            owner.SelectedBrowserTreeNode = node;
            return true;
        }
        return node.Category is "WorkspaceRoot" or "WorkspaceFolder";
    }

    /// <summary>解析树节点对应的模型工作台实例。</summary>
    private WorkbenchViewModel ResolveTargetModelVm(BrowserTreeNodeViewModel? node)
    {
        if (node?.Owner is { } owner) return owner;
        if (node?.Category == "Model")
        {
            return Workspace.Documents.FirstOrDefault(d => string.Equals(d.CurrentDocument.Id, node.ObjectId, StringComparison.Ordinal)) ?? this;
        }

        return this;
    }

    /// <summary>解析图纸树节点对应的模型工作台与图纸标识。</summary>
    private (WorkbenchViewModel Vm, string DiagramId) ResolveDiagramNode(BrowserTreeNodeViewModel node)
    {
        if (node.Category == "ModelDiagram" && node.ObjectId.Split('|', 2) is [var docId, var diagId])
        {
            WorkbenchViewModel vm = node.Owner ?? Workspace.Documents.FirstOrDefault(d => string.Equals(d.CurrentDocument.Id, docId, StringComparison.Ordinal)) ?? this;
            return (vm, diagId);
        }

        return (node.Owner ?? this, node.ObjectId);
    }
}
