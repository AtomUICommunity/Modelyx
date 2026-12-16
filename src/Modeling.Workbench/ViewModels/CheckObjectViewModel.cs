using CommunityToolkit.Mvvm.ComponentModel;

namespace Modeling.Workbench.ViewModels;

/// <summary>检查对象选择列表中的一项，图形选择可包含表的列、键和索引。</summary>
public sealed partial class CheckObjectViewModel(string id, string description, string? tableId = null) : ObservableObject
{
    /// <summary>获取用于校验结果和图符匹配的对象标识。</summary>
    public string Id { get; } = id;

    /// <summary>获取对象类别及限定名称。</summary>
    public string Description { get; } = description;

    /// <summary>获取列、键或索引所属的表标识。</summary>
    public string? TableId { get; } = tableId;

    /// <summary>获取或设置是否报告这个对象的检查结果。</summary>
    [ObservableProperty] private bool _isSelected = true;
}
