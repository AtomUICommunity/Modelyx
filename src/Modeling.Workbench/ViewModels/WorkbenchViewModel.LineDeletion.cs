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

    /// <summary>右键目标可能不在当前图纸上，按模型标识统计所有图纸，再由用户确认删除。</summary>
    private void RequestDeleteBrowserRelation(BrowserTreeNodeViewModel node)
    {
        if (IsConnectionEditOpen || node.Owner != this || !TryBeginModelEdit("删除模型关系")) return;
        string id = node.ObjectId;
        bool isKey = node.Category == "ForeignKey";
        string? name = isKey ? CurrentDocument.FindForeignKey(id)?.ConstraintName
            : CurrentDocument.ConceptualRelationships.FirstOrDefault(r => r.Id == id)?.DisplayName
              ?? CurrentDocument.LogicalRelationships.FirstOrDefault(r => r.Id == id)?.DisplayName;
        if (name == null) return;
        var sheet = CurrentDocument.Diagrams.FirstOrDefault(d => d.EdgeSymbols.Any(e => e.ModelRelationId == id));
        var impact = _session.AnalyzeConnectionRemoval(sheet?.Id, id);
        string kind = isKey ? "外键" : "关系";
        string description = $"确定从模型“{DocumentDisplayName}”中删除{kind}“{name}”吗？"
            + (isKey ? "保留表、列和索引。" : "保留实体和属性，其他模型不会同步删除。");
        ShowConnectionEdit($"从模型删除{kind}", impact, null, edit =>
        {
            if (isKey) _session.DeleteForeignKey(id, edit.DeleteSharedNotes);
            else _session.DeleteEntityRelationship(id, edit.DeleteSharedNotes);
            ClearInspectorSelection();
            StatusMessage = $"已删除{kind}“{name}”，可撤销。";
        }, description: description);
    }

    private void WithNoteChoice(string title, string target, Action<bool> commit, bool onlyHere = false)
    {
        var impact = _session.AnalyzeConnectionRemoval(ActiveDiagramId, target, onlyHere);
        if (impact.Shared == 0 && impact.Exclusive == 0) { commit(false); return; }
        ShowConnectionEdit(title, impact, null, edit => commit(edit.DeleteSharedNotes));
    }

    private void ShowConnectionEdit(string title, ConnectionImpact impact, ForeignKeyReconnect? plan,
        Action<ConnectionEditViewModel> commit, ConceptualReconnect? conceptual = null, string? description = null)
    {
        var snapshot = CurrentDocument;
        var diagramId = ActiveDiagramId;
        ConnectionEdit = new(title, impact, plan, edit =>
        {
            if (ConnectionEdit != edit || !ReferenceEquals(snapshot, CurrentDocument) || diagramId != ActiveDiagramId)
                throw new InvalidOperationException("模型已变更，请取消并重新操作。");
            commit(edit);
        }, () => ConnectionEdit = null, conceptual, description);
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
