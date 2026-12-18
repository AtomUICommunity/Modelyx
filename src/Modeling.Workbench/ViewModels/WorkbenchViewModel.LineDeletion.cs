using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Application.Sessions;
using Modeling.Workbench.Canvas;
using Modeling.Domain.Diagrams;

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
        string diagramId = ActiveDiagramId!;
        WithNoteChoice("仅从本图移除连线", symbol, shared =>
        {
            _session.RemoveConnectionFromDiagram(diagramId, symbol, shared);
            ClearInspectorSelection();
            RefreshCanvasProjection();
            StatusMessage = "已从本图移除连线，模型关系已保留，可撤销。";
        }, onlyHere: true);
    }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsConnectionEditOpen))]
    private ConnectionEditViewModel? _connectionEdit;
    public bool IsConnectionEditOpen => ConnectionEdit != null;

    private void WithNoteChoice(string title, string target, Action<bool> commit, bool onlyHere = false)
    {
        var impact = _session.AnalyzeConnectionRemoval(ActiveDiagramId, target, onlyHere);
        if (impact.Shared == 0 && impact.Exclusive == 0) { commit(false); return; }
        ShowConnectionEdit(title, impact, null, edit => commit(edit.DeleteSharedNotes));
    }

    private void ShowConnectionEdit(string title, ConnectionImpact impact, ForeignKeyReconnect? plan,
        Action<ConnectionEditViewModel> commit, ConceptualReconnect? conceptual = null)
    {
        var snapshot = CurrentDocument;
        var diagramId = ActiveDiagramId;
        ConnectionEdit = new(title, impact, plan, edit =>
        {
            if (ConnectionEdit != edit || !ReferenceEquals(snapshot, CurrentDocument) || diagramId != ActiveDiagramId)
                throw new InvalidOperationException("模型已变更，请取消并重新操作。");
            commit(edit);
        }, () => ConnectionEdit = null, conceptual);
    }

    [RelayCommand]
    private void ReconnectForeignKey(CanvasReconnect request)
    {
        if (ActiveDiagramId == null || IsConnectionEditOpen || !TryBeginModelEdit("改接关系")) return;
        try
        {
            if (CurrentDocument.FindDiagram(ActiveDiagramId)?.Kind == DiagramKind.ConceptualEr)
            {
                var conceptual = new ConceptualReconnect(CurrentDocument, ActiveDiagramId, request.EdgeSymbolId,
                    request.MoveSource, request.DestinationSymbolId);
                ShowConnectionEdit("改接概念关系", _session.AnalyzeConnectionRemoval(ActiveDiagramId, request.EdgeSymbolId),
                    null, edit =>
                    {
                        SelectForeignKey(_session.ReconnectConceptualRelationship(conceptual, edit.DeleteSharedNotes));
                        StatusMessage = "已改接概念关系，可一次撤销。";
                    }, conceptual);
                return;
            }
            var plan = new ForeignKeyReconnect(CurrentDocument, ActiveDiagramId, request.EdgeSymbolId,
                request.MoveSource, request.DestinationSymbolId);
            var impact = _session.AnalyzeConnectionRemoval(ActiveDiagramId, request.EdgeSymbolId);
            ShowConnectionEdit("改接外键", impact, plan, edit =>
            {
                var key = edit.Target!;
                var id = _session.ReconnectForeignKey(plan, key.Id, key.IsIndex,
                    edit.Rows.Select(r => r.Selected!.Id!).ToArray(), edit.DeleteSharedNotes);
                SelectForeignKey(id);
                StatusMessage = "已改接外键，可一次撤销。";
            });
        }
        catch (InvalidOperationException ex) { StatusMessage = ex.Message; }
    }
}
