using Modeling.Application.Sessions;
using CommunityToolkit.Mvvm.Input;
using Modeling.Workbench.Canvas;
using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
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
