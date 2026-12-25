using Modeling.Application.Sessions;
using CommunityToolkit.Mvvm.Input;
using Modeling.Workbench.Canvas;
using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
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
