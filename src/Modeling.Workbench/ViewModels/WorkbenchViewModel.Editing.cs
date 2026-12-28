using Modeling.Application.Sessions;
using CommunityToolkit.Mvvm.Input;
using Modeling.Workbench.Canvas;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>仅在当前 ER 图与模型的原生格式匹配时显示默认图纸命令，避免保存时丢失跨类型引用。</summary>
    public bool SupportsDefaultDiagram => (CurrentDocument.Kind, ActiveDiagramKind) is
        (ModelKind.Conceptual, DiagramKind.ConceptualEr) or
        (ModelKind.Logical, DiagramKind.LogicalEr) or
        (ModelKind.Physical, DiagramKind.PhysicalEr);

    /// <summary>当前图纸是否被模型显式指定为默认图纸。旧文件仅按顺序打开首图时仍可明确指定。</summary>
    public bool IsActiveDiagramDefault => ActiveDiagramId is { } id && id == CurrentDocument.DefaultDiagramId;

    /// <summary>只读评审、图纸已失效或已经是默认图纸时禁用命令，重复操作不污染撤销历史。</summary>
    private bool CanSetDefaultDiagram => SupportsDefaultDiagram && !_session.IsReadOnly && !IsActiveDiagramDefault
        && ActiveDiagramId is { } id && CurrentDocument.FindDiagram(id) != null;

    /// <summary>用一次可撤销编辑记录模型下次打开的图纸，不改变当前视图和对象树顺序。</summary>
    [RelayCommand(CanExecute = nameof(CanSetDefaultDiagram))]
    private void SetDefaultDiagram()
    {
        if (!Workspace.Documents.Contains(this) || !CanSetDefaultDiagram || ActiveDiagramId is not { } id) return;
        var description = Localization.UiText.Get("SetDefaultDiagram");
        if (!TryBeginModelEdit(description)) return;
        _session.ExecuteEdit(description, doc => doc.DefaultDiagramId = id);
        SetStatus("DefaultDiagramSet", CurrentDocument.FindDiagram(id)!.Name);
    }

    /// <summary>对象树只允许在同一模型和包内排列同类数据模型图纸。</summary>
    internal bool CanReorderDiagram(BrowserTreeNodeViewModel source, BrowserTreeNodeViewModel target)
    {
        if (_session.IsReadOnly || source.Owner != this || target.Owner != this ||
            source.Category != "ModelDiagram" || target.Category != "ModelDiagram") return false;
        var from = CurrentDocument.FindDiagram(ResolveDiagramNode(source).DiagramId);
        var to = CurrentDocument.FindDiagram(ResolveDiagramNode(target).DiagramId);
        return from is { Kind: DiagramKind.ConceptualEr or DiagramKind.LogicalEr or DiagramKind.PhysicalEr }
            && to != null && from.Kind == to.Kind && from.PackageId == to.PackageId && from.PackageName == to.PackageName;
    }

    /// <summary>松开鼠标时一次性移动图纸，不改变模型默认图纸或当前画布。</summary>
    internal void ReorderDiagram(BrowserTreeNodeViewModel source, BrowserTreeNodeViewModel target, bool after)
    {
        if (!CanReorderDiagram(source, target) || !Workspace.Documents.Contains(this)) return;
        string id = ResolveDiagramNode(source).DiagramId;
        string targetId = ResolveDiagramNode(target).DiagramId;
        int from = CurrentDocument.Diagrams.FindIndex(d => d.Id == id);
        int to = CurrentDocument.Diagrams.FindIndex(d => d.Id == targetId) + (after ? 1 : 0);
        if (to > from) to--;
        if (from == to) return;

        Workspace.ActiveDocument = this;
        string name = CurrentDocument.Diagrams[from].Name;
        _session.ExecuteEdit(Localization.UiText.Get("ReorderDiagrams"), doc =>
        {
            // 原文件未声明默认图时，首次改变首图位置要保留用户原先打开的图纸。
            if (from == 0 || to == 0) doc.DefaultDiagramId ??= doc.Diagrams[0].Id;
            var diagram = doc.Diagrams[from];
            doc.Diagrams.RemoveAt(from);
            doc.Diagrams.Insert(to, diagram);
        });
        SetStatus("DiagramReordered", name);
    }

    [RelayCommand]
    private void MoveCanvasColumn(CanvasColumnMove request)
    {
        if (ActiveDiagramId is null || !TryBeginModelEdit("调整字段顺序") ||
            CurrentDocument.FindDiagram(ActiveDiagramId) is not { } diagram) return;
        if (diagram.Kind == DiagramKind.ConceptualEr)
        {
            if (!diagram.NodeSymbols.Any(s => s.Kind == DiagramSymbolKind.ConceptualEntity &&
                s.ModelObjectId == request.TableId)) return;
            if (_session.MoveConceptualAttribute(request.TableId, request.ColumnId, request.TargetColumnId))
                StatusMessage = "已调整属性顺序，可撤销。";
            return;
        }
        if (!diagram.TableSymbols.Any(s => s.TableId == request.TableId) ||
            CurrentDocument.FindTable(request.TableId) is not { } table) return;
        int from = table.Columns.FindIndex(c => c.Id == request.ColumnId);
        int to = table.Columns.FindIndex(c => c.Id == request.TargetColumnId);
        if (from < 0 || to < 0 || from == to) return;
        _session.MoveColumn(table.Id, request.ColumnId, to - from);
        SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => c.Id == request.ColumnId);
        StatusMessage = "已调整字段顺序，可撤销。";
    }

    /// <summary>提交当前图纸内的外键折线修改，单击及取消不进入模型撤销栈。</summary>
    [RelayCommand]
    private void UpdateEdgeBendPoints(CanvasBendPointRequest? request)
    {
        if (request is null || ActiveDiagramId == null || !TryBeginModelEdit("调整外键折点")) return;
        _session.UpdateForeignKeyBendPoints(ActiveDiagramId, request.FkSymbolId, request.BendPoints);
    }

    /// <summary>所有直接写模型的工作台命令在改变选择、建立新对象或移动图元之前检查权限。</summary>
    /// <param name="operation">用户触发的操作，用作错误窗口标题。</param>
    /// <returns>角色可编辑时继续执行，否则已显示可确认的错误。</returns>
    private bool TryBeginModelEdit(string operation)
    {
        if (!_session.IsReadOnly) return true;
        // 拖动与缩放过程中画布使用就地修改的投影。拒绝提交时按未修改的文档重绘。
        RefreshCanvasProjection();
        ShowFileError(operation, DocumentSession.ReadOnlyMessage);
        return false;
    }
}
