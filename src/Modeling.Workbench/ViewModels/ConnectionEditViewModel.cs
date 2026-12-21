using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Sessions;

namespace Modeling.Workbench.ViewModels;

public sealed partial class ConnectionMappingRow : ObservableObject
{
    public required string ParentColumn { get; init; }
    public required IReadOnlyList<ModelPropertyChoice> Choices { get; init; }
    [ObservableProperty] private ModelPropertyChoice? _selected;
}

/// <summary>改接和普通清除共用同一批注选择。取消只关闭窗口，不执行文档命令。</summary>
public sealed partial class ConnectionEditViewModel : ObservableObject
{
    private readonly ForeignKeyReconnect? _plan;
    private readonly Action<ConnectionEditViewModel> _commit;
    private readonly Action _close;

    public string Title { get; }
    public string ImpactText { get; }
    public bool HasSharedNotes { get; }
    public bool IsReconnect { get; }
    public bool RequiresMapping => _plan != null;
    public string MappingHint { get; } = "";
    public IReadOnlyList<ReferenceTarget> Targets => _plan?.Targets ?? [];
    [ObservableProperty] private ReferenceTarget? _target;
    [ObservableProperty] private IReadOnlyList<ConnectionMappingRow> _rows = [];
    [ObservableProperty] private bool _deleteSharedNotes;
    [ObservableProperty] private string _error = "";

    public ConnectionEditViewModel(string title, ConnectionImpact impact, ForeignKeyReconnect? plan,
        Action<ConnectionEditViewModel> commit, Action close, ConceptualReconnect? conceptual = null, string? description = null)
    {
        Title = title;
        _plan = plan;
        IsReconnect = plan != null || conceptual != null;
        _commit = commit;
        _close = close;
        HasSharedNotes = impact.Shared > 0;
        ImpactText = $"将清除 {impact.Diagrams} 张图纸上的相关连线和 {impact.Exclusive} 条独占批注。"
            + (HasSharedNotes ? $"另有 {impact.Shared} 条共享批注，默认保留其余关联。" : "");
        if (description != null)
            ImpactText = description + (impact.Diagrams == 0 ? "\n该对象在所有图纸上均无连线。" : "\n" + ImpactText);
        if (conceptual != null)
        {
            ImpactText = $"将删除原概念关系“{conceptual.Original.DisplayName}”及其注释，仅在当前图纸建立新关系" +
                $"“{conceptual.One.DisplayName} → {conceptual.Two.DisplayName}”。保留角色、基数、依赖设置和全部属性。\n" + ImpactText;
            return;
        }
        if (plan == null) return;
        ImpactText = $"将删除原外键 {plan.Original.ConstraintName} 及其注释，仅在当前图纸创建新关系，保留所有字段。\n" + ImpactText;
        MappingHint = $"父表 {plan.Parent.GetQualifiedCode()} → 子表 {plan.Child.GetQualifiedCode()}\n" +
            (Targets.Count == 0 ? "父表没有可用的键或唯一索引，请取消并先配置目标键。" :
             plan.SuggestedTarget != null ? "已匹配兼容的键和列，请确认。" : "请选定目标键和每一组子列。只列出符合类型和引用规则的字段。");
        Target = plan.SuggestedTarget;
    }

    partial void OnTargetChanged(ReferenceTarget? value)
    {
        Error = "";
        if (value == null || _plan == null) { Rows = []; return; }
        Rows = value.Columns.Select((parent, i) =>
        {
            var choices = _plan.Child.Columns.Where(c => _plan.CanMap(parent, c))
                .Select(c => new ModelPropertyChoice(c.Id, $"{c.Code}（{c.DisplayName}）")).ToArray();
            return new ConnectionMappingRow
            {
                ParentColumn = $"{parent.Code} ({parent.LogicalType})",
                Choices = choices,
                Selected = value == _plan.SuggestedTarget ? choices.FirstOrDefault(c => c.Id == _plan.SuggestedChildren[i]) : null
            };
        }).ToArray();
        if (Rows.Any(r => r.Choices.Count == 0)) Error = "有父列找不到兼容子列。请改选目标键，或取消并先调整表结构。";
    }

    [RelayCommand]
    private void Confirm()
    {
        if (RequiresMapping && (Target == null || Rows.Count == 0 || Rows.Any(r => r.Selected?.Id == null)))
        {
            Error = "请先选择目标键，并为每个父列选择兼容子列。";
            return;
        }
        try
        {
            _commit(this);
            _close();
        }
        catch (InvalidOperationException ex) { Error = ex.Message; }
    }

    [RelayCommand] private void Cancel() => _close();
}
