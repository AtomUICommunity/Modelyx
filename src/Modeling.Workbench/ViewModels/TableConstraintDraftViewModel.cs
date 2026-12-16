using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>表属性中一个键或索引的草稿，保留未在列表中编辑的导入元数据。</summary>
public sealed partial class TableConstraintDraftViewModel : ObservableObject
{
    private readonly TableKey? _key;
    private readonly TableIndex? _index;

    /// <summary>载入主键或候选键和有序列。</summary>
    public TableConstraintDraftViewModel(TableKey key, IReadOnlyList<TablePropertyColumnViewModel> columns)
    {
        _key = key;
        _name = key.Name;
        _isMarked = key.IsPrimary;
        foreach (string id in key.ColumnIds)
            Members.Add(new(id, columns.FirstOrDefault(c => c.Id == id), false));
    }

    /// <summary>载入索引和每个列的排序方向。</summary>
    public TableConstraintDraftViewModel(TableIndex index, IReadOnlyList<TablePropertyColumnViewModel> columns)
    {
        _index = index;
        _name = index.Name;
        _isMarked = index.IsUnique;
        foreach (IndexColumn item in index.Columns)
            Members.Add(new(item.ColumnId, columns.FirstOrDefault(c => c.Id == item.ColumnId), item.Direction == IndexSortDirection.Descending));
    }

    /// <summary>保留数据库约束或索引的稳定标识。</summary>
    public string Id => _key?.Id ?? _index!.Id;
    /// <summary>用于列表和约束定义的名称。</summary>
    [ObservableProperty] private string _name;
    /// <summary>在键页表示主键，在索引页表示唯一索引。</summary>
    [ObservableProperty] private bool _isMarked;
    /// <summary>按用户指定顺序排列的列。</summary>
    public ObservableCollection<TableConstraintMemberViewModel> Members { get; } = [];

    /// <summary>判断内容和列顺序是否偏离载入时的快照。</summary>
    public bool HasChanges => _key is { } key
        ? Name != key.Name || IsMarked != key.IsPrimary || !Members.Select(m => m.ColumnId).SequenceEqual(key.ColumnIds)
        : Name != _index!.Name || IsMarked != _index.IsUnique
            || !Members.Select(m => (m.ColumnId, m.Direction)).SequenceEqual(_index.Columns.Select(c => (c.ColumnId, c.Direction)));

    /// <summary>构建保持原始来源引用的键定义。</summary>
    public TableKey ToKey()
    {
        TableKey key = _key!.Clone();
        key.Name = Name.Trim();
        key.IsPrimary = IsMarked;
        key.ColumnIds = Members.Select(m => m.ColumnId).ToList();
        return key;
    }

    /// <summary>构建索引定义，过滤条件、注释和禁用状态照原样保存。</summary>
    public TableIndex ToIndex()
    {
        TableIndex index = _index!.Clone();
        index.Name = Name.Trim();
        index.IsUnique = IsMarked;
        index.Columns = Members.Select(m => new IndexColumn { ColumnId = m.ColumnId, Direction = m.Direction }).ToList();
        return index;
    }
}
