using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>键或索引草稿中的一项列引用。悬空引用仍可见并可移除。</summary>
public sealed partial class TableConstraintMemberViewModel(string columnId, TablePropertyColumnViewModel? column, bool descending) : ObservableObject
{
    /// <summary>列标识独立于用户可改的列名。</summary>
    public string ColumnId { get; } = columnId;
    /// <summary>对应同一属性窗口的列草稿。</summary>
    public TablePropertyColumnViewModel? Column { get; } = column;
    /// <summary>关联列已丢失时显示原标识，方便用户定位需替换的引用。</summary>
    public bool IsMissing => Column is null;
    /// <summary>仅索引列支持降序。</summary>
    [ObservableProperty] private bool _isDescending = descending;
    /// <summary>将复选框状态映射到领域排序方向。</summary>
    public IndexSortDirection Direction => IsDescending ? IndexSortDirection.Descending : IndexSortDirection.Ascending;
}
