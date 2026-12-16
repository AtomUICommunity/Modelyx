using CommunityToolkit.Mvvm.Input;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>仅显式右键操作隐藏线条，常规删除直接清理模型关系。</summary>
    private string? ConnectionSymbol(string? target)
    {
        if (string.IsNullOrWhiteSpace(target) || ActiveDiagramId is null ||
            CurrentDocument.FindDiagram(ActiveDiagramId) is not { } sheet) return null;
        return sheet.ForeignKeySymbols.FirstOrDefault(s => s.Id == target || s.ForeignKeyId == target)?.Id
            ?? sheet.EdgeSymbols.FirstOrDefault(s => s.Id == target || s.ModelRelationId == target)?.Id;
    }

    /// <summary>空白处、表和注释无法使用隐藏连线操作。</summary>
    private bool CanHideConnection(string? target) => ConnectionSymbol(target) != null;

    /// <summary>仅从当前图纸移除所选图符，其他图纸和模型对象不变。</summary>
    [RelayCommand(CanExecute = nameof(CanHideConnection))]
    private void HideConnection(string? target)
    {
        if (ConnectionSymbol(target) is not { } symbol || !TryBeginModelEdit("隐藏连线")) return;
        _session.RemoveConnectionFromDiagram(ActiveDiagramId!, symbol);
        ClearInspectorSelection();
        RefreshCanvasProjection();
        StatusMessage = "已从本图移除连线，模型关系已保留，可撤销。";
    }
}
