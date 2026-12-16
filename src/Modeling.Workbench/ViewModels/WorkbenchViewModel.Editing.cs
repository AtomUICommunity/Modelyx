using Modeling.Application.Sessions;
using CommunityToolkit.Mvvm.Input;
using Modeling.Workbench.Canvas;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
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
