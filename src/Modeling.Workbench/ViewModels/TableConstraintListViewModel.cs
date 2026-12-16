using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

/// <summary>提供键和索引页签共用的行编辑、列选择和顺序调整，以草稿形式通知表属性窗口。</summary>
public sealed partial class TableConstraintListViewModel : ObservableObject
{
    private readonly IReadOnlyList<TablePropertyColumnViewModel> _columns;
    private readonly Action _changed;
    private readonly Func<string, bool> _canRemove;

    /// <summary>初始化当前页签，绑定同一份列草稿和表属性提交状态。</summary>
    public TableConstraintListViewModel(bool isIndex, IReadOnlyList<TablePropertyColumnViewModel> columns, Action changed, Func<string, bool> canRemove)
    {
        IsIndex = isIndex;
        _columns = columns;
        _changed = changed;
        _canRemove = canRemove;
    }

    /// <summary>索引页允许编辑每列的排序方向。</summary>
    public bool IsIndex { get; }
    /// <summary>键页的标记表示主键，索引页的标记表示唯一性。</summary>
    public string MarkLabel => IsIndex ? "唯一索引" : "主键";
    /// <summary>当前页签内所有约束。</summary>
    public ObservableCollection<TableConstraintDraftViewModel> Items { get; } = [];
    /// <summary>当前编辑的键或索引。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection))] private TableConstraintDraftViewModel? _selected;
    /// <summary>列表当前是否存在可编辑的约束。</summary>
    public bool HasSelection => Selected is not null;
    /// <summary>当前选中的有序列条目。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedMember))] private TableConstraintMemberViewModel? _selectedMember;
    /// <summary>是否可以移动、移除或修改当前关联列。</summary>
    public bool HasSelectedMember => SelectedMember is not null;
    /// <summary>可用于追加的本表列。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasAvailableColumn))] private TablePropertyColumnViewModel? _availableColumn;
    /// <summary>表内是否还有当前约束尚未使用的可选列。</summary>
    public bool HasAvailableColumn => AvailableColumn is not null;
    /// <summary>候选列不包含当前键或索引已选择的列。</summary>
    public IReadOnlyList<TablePropertyColumnViewModel> AvailableColumns => Selected is { } row
        ? _columns.Where(c => row.Members.All(m => m.ColumnId != c.Id)).ToArray() : [];

    /// <summary>从当前模型加载所有行，保留刚刚操作的键或索引。</summary>
    public void Load(Table table, string? selectedId)
    {
        foreach (var item in Items)
        {
            item.PropertyChanged -= RowChanged;
            foreach (var member in item.Members) member.PropertyChanged -= MemberChanged;
        }
        Items.Clear();
        IEnumerable<TableConstraintDraftViewModel> rows = IsIndex
            ? table.Indexes.Select(i => new TableConstraintDraftViewModel(i, _columns))
            : table.Keys.Select(k => new TableConstraintDraftViewModel(k, _columns));
        foreach (var row in rows) Attach(row);
        Selected = Items.FirstOrDefault(i => i.Id == selectedId) ?? Items.FirstOrDefault();
    }

    /// <summary>接入当前行和列排序方向的变更通知。</summary>
    private void Attach(TableConstraintDraftViewModel row)
    {
        row.PropertyChanged += RowChanged;
        foreach (var member in row.Members) member.PropertyChanged += MemberChanged;
        Items.Add(row);
    }

    /// <summary>选择新的主键时自动降级此前主键，并使主键列不可空。</summary>
    private void RowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsIndex && e.PropertyName == nameof(TableConstraintDraftViewModel.IsMarked)
            && sender is TableConstraintDraftViewModel { IsMarked: true } primary)
        {
            foreach (var other in Items.Where(k => k != primary)) other.IsMarked = false;
            foreach (var member in primary.Members)
                if (member.Column is { } column) column.Mandatory = true;
        }
        _changed();
    }

    /// <summary>立即反映升降序变更。</summary>
    private void MemberChanged(object? sender, PropertyChangedEventArgs e) => _changed();

    /// <summary>选择另一行时同步其列清单与可用列。</summary>
    partial void OnSelectedChanged(TableConstraintDraftViewModel? value)
    {
        SelectedMember = value?.Members.FirstOrDefault();
        RefreshChoices();
    }

    /// <summary>新增或删除表列后刷新候选项。</summary>
    public void RefreshChoices()
    {
        var previous = AvailableColumn;
        OnPropertyChanged(nameof(AvailableColumns));
        var choices = AvailableColumns;
        AvailableColumn = choices.FirstOrDefault(c => c.Id == previous?.Id) ?? choices.FirstOrDefault();
    }

    /// <summary>在独立页签新增空行，允许提交前选择或重排所需的复合列。</summary>
    [RelayCommand]
    private void Add()
    {
        string prefix = IsIndex ? "Index_" : "Key_";
        int suffix = 1;
        while (Items.Any(i => string.Equals(i.Name, prefix + suffix, StringComparison.OrdinalIgnoreCase))) suffix++;
        string name = prefix + suffix;
        var row = IsIndex ? new TableConstraintDraftViewModel(new TableIndex { Name = name }, _columns)
            : new TableConstraintDraftViewModel(new TableKey { Name = name }, _columns);
        Attach(row);
        Selected = row;
        _changed();
    }

    /// <summary>移除当前约束草稿，原表在应用前保持原样。</summary>
    [RelayCommand]
    private void Remove()
    {
        if (Selected is not { } row || !_canRemove(row.Id)) return;
        int index = Items.IndexOf(row);
        row.PropertyChanged -= RowChanged;
        foreach (var member in row.Members) member.PropertyChanged -= MemberChanged;
        Items.Remove(row);
        Selected = Items.Count > 0 ? Items[Math.Min(index, Items.Count - 1)] : null;
        _changed();
    }

    /// <summary>追加当前选择的列，新索引列默认使用升序。</summary>
    [RelayCommand]
    private void AddMember()
    {
        if (Selected is not { } row || AvailableColumn is not { } col || row.Members.Any(m => m.ColumnId == col.Id)) return;
        var member = new TableConstraintMemberViewModel(col.Id, col, false);
        member.PropertyChanged += MemberChanged;
        row.Members.Add(member);
        if (!IsIndex && row.IsMarked) col.Mandatory = true;
        SelectedMember = member;
        RefreshChoices();
        _changed();
    }

    /// <summary>列页 P 标记使用同一主键草稿，首次勾选时建立默认主键。</summary>
    public void SetPrimaryMember(TablePropertyColumnViewModel column, bool included, string tableCode)
    {
        var primary = Items.FirstOrDefault(k => k.IsMarked);
        if (primary is null && included)
        {
            string preferred = "PK_" + tableCode.Trim();
            string name = preferred;
            int suffix = 1;
            while (Items.Any(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase))) name = preferred + "_" + suffix++;
            primary = new(new TableKey { Name = name, IsPrimary = true }, _columns);
            Attach(primary);
        }
        if (primary is null) return;
        Selected = primary;
        var existing = primary.Members.FirstOrDefault(m => m.ColumnId == column.Id);
        if (included && existing is null)
        {
            AvailableColumn = column;
            AddMember();
        }
        else if (!included && existing is not null)
        {
            SelectedMember = existing;
            if (primary.Members.Count == 1) Remove();
            else RemoveMember();
        }
    }

    /// <summary>从选定键或索引中解除列关联。</summary>
    [RelayCommand]
    private void RemoveMember()
    {
        if (Selected is not { } row || SelectedMember is not { } member) return;
        int index = row.Members.IndexOf(member);
        if (index < 0) return;
        member.PropertyChanged -= MemberChanged;
        row.Members.RemoveAt(index);
        SelectedMember = row.Members.Count == 0 ? null : row.Members[Math.Min(index, row.Members.Count - 1)];
        RefreshChoices();
        _changed();
    }

    /// <summary>以选定行为单位调整复合列次序。</summary>
    [RelayCommand]
    private void MoveMember(string direction)
    {
        if (Selected is not { } row || SelectedMember is not { } member) return;
        int from = row.Members.IndexOf(member);
        int to = direction == "up" ? from - 1 : from + 1;
        if (from < 0 || to < 0 || to >= row.Members.Count) return;
        row.Members.Move(from, to);
        SelectedMember = member;
        _changed();
    }

    /// <summary>表列删除时同步清理各行的列引用，防止重新写入已删除的列。</summary>
    public void RemoveColumn(string id)
    {
        foreach (var row in Items)
            foreach (var member in row.Members.Where(m => m.ColumnId == id).ToArray())
            {
                member.PropertyChanged -= MemberChanged;
                row.Members.Remove(member);
            }
        if (SelectedMember?.ColumnId == id) SelectedMember = Selected?.Members.FirstOrDefault();
        RefreshChoices();
    }

    /// <summary>检查表内命名和复合列，出错时选中对应约束和列供继续修正。</summary>
    public string? Validate()
    {
        string type = IsIndex ? "索引" : "键";
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Items)
        {
            string? error = null;
            TableConstraintMemberViewModel? invalid = null;
            if (string.IsNullOrWhiteSpace(row.Name)) error = type + "名称不能为空。";
            else if (!names.Add(row.Name.Trim())) error = $"表内的{type}名称“{row.Name}”重复。";
            else if (row.Members.Count == 0) error = $"{type}“{row.Name}”至少需要一列。";
            else
            {
                HashSet<string> members = new(StringComparer.Ordinal);
                foreach (var member in row.Members)
                {
                    if (member.Column is null) error = $"{type}“{row.Name}”引用的列不存在，请移除该引用并选择有效列。";
                    else if (!members.Add(member.ColumnId)) error = $"{type}“{row.Name}”重复引用了列“{member.Column.Code}”。";
                    else if (!IsIndex && row.IsMarked && !member.Column.Mandatory) error = $"主键列“{member.Column.Code}”必须设为必填。";
                    if (error is not null) { invalid = member; break; }
                }
            }
            if (error is not null) { Selected = row; if (invalid != null) SelectedMember = invalid; return error; }
        }
        if (!IsIndex && Items.Count(k => k.IsMarked) > 1)
        {
            Selected = Items.Last(k => k.IsMarked);
            return "一张表只能有一个主键，请取消多余的主键标记。";
        }
        return null;
    }
}
