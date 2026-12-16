using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Application.Diff;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示差异比较预览面板中的单条可勾选变更项，支持实时同步勾选状态到底层 <see cref="ModelDiffItem"/>。
/// </summary>
public sealed partial class DiffItemViewModel : ObservableObject
{
    private readonly ModelDiffItem _sourceItem;

    /// <summary>
    /// 包装底层差异模型条目初始化视图项。
    /// </summary>
    /// <param name="sourceItem">应用层产出的差异条目。</param>
    public DiffItemViewModel(ModelDiffItem sourceItem)
    {
        _sourceItem = sourceItem ?? throw new ArgumentNullException(nameof(sourceItem));
        _isSelected = sourceItem.IsSelected;
    }

    /// <summary>
    /// 获取或设置用户是否勾选应用该差异变更。
    /// </summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>
    /// 获取底层应用层差异条目实例。
    /// </summary>
    public ModelDiffItem SourceItem => _sourceItem;

    /// <summary>
    /// 获取差异对象标题。
    /// </summary>
    public string Title => _sourceItem.Title;

    /// <summary>
    /// 获取差异说明摘要。
    /// </summary>
    public string Summary => _sourceItem.Summary;

    /// <summary>
    /// 获取疑似改名歧义提示信息。
    /// </summary>
    public string AmbiguityHint => _sourceItem.AmbiguityHint ?? string.Empty;

    /// <summary>
    /// 获取是否存在歧义提示需要展示。
    /// </summary>
    public bool HasAmbiguityHint => !string.IsNullOrWhiteSpace(_sourceItem.AmbiguityHint);

    /// <summary>
    /// 获取属性级细粒度变更明细单行/多行摘要文本。
    /// </summary>
    public string PropertyChangesSummary => _sourceItem.PropertyChanges.Count == 0
        ? string.Empty
        : string.Join(" ｜ ", _sourceItem.PropertyChanges.Select(p => $"{p.PropertyPath}: {p.CurrentValue} → {p.IncomingValue}"));

    /// <summary>
    /// 获取是否存在属性级细粒度差异条目。
    /// </summary>
    public bool HasPropertyChanges => !_sourceItem.SupportsFieldSelection && _sourceItem.PropertyChanges.Count > 0;

    /// <summary>
    /// 获取变更状态中文标签。
    /// </summary>
    public string StatusLabel => _sourceItem.ChangeKind switch
    {
        DiffChangeKind.Added => "新增",
        DiffChangeKind.Modified => "修改",
        DiffChangeKind.Removed => "删除",
        DiffChangeKind.PendingConfirmation => "待确认",
        _ => "变更"
    };

    /// <summary>
    /// 获取与状态匹配的 Ant Design 标签颜色。
    /// </summary>
    public string StatusColor => _sourceItem.ChangeKind switch
    {
        DiffChangeKind.Added => "green",
        DiffChangeKind.Modified => "blue",
        DiffChangeKind.Removed => "red",
        DiffChangeKind.PendingConfirmation => "orange",
        _ => "default"
    };

    /// <summary>
    /// 当勾选状态变化时同步回底层 <see cref="ModelDiffItem.IsSelected"/>。
    /// </summary>
    /// <param name="value">最新勾选状态。</param>
    partial void OnIsSelectedChanged(bool value)
    {
        _sourceItem.IsSelected = value;
    }
}
