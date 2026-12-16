using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.ObjectOriented;

namespace Modeling.Workbench.ViewModels;

/// <summary>类属性或操作列表的选择、增删、排序与校验。</summary>
public sealed partial class OomMemberListViewModel(bool operations, Action changed) : ObservableObject
{
    /// <summary>操作页需要参数和抽象标记，字段页需要默认值。</summary>
    public bool IsOperations { get; } = operations;
    /// <summary>编辑器显示的类型字段名。</summary>
    public string TypeLabel => IsOperations ? "返回类型" : "数据类型";
    /// <summary>编辑器显示的签名或默认值字段名。</summary>
    public string DetailLabel => IsOperations ? "参数签名" : "默认值";
    /// <summary>UML 支持的可见性选项。</summary>
    public IReadOnlyList<OomVisibility> Visibilities { get; } = Enum.GetValues<OomVisibility>();
    /// <summary>当前有序成员集合。</summary>
    public ObservableCollection<OomMemberDraftViewModel> Items { get; } = [];
    /// <summary>选中的实际成员。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection))] private OomMemberDraftViewModel? _selected;
    /// <summary>选中成员时才显示编辑区。</summary>
    public bool HasSelection => Selected is not null;

    /// <summary>载入指定分类器对应列表，并恢复目标成员。</summary>
    public void Load(OomClassifier classifier, string? memberId)
    {
        foreach (var row in Items) row.PropertyChanged -= MemberChanged;
        Items.Clear();
        var rows = IsOperations ? classifier.Operations.Select(o => new OomMemberDraftViewModel(o))
            : classifier.Attributes.Select(a => new OomMemberDraftViewModel(a));
        foreach (var row in rows) { row.PropertyChanged += MemberChanged; Items.Add(row); }
        Selected = Items.FirstOrDefault(r => r.Id == memberId) ?? Items.FirstOrDefault();
    }

    /// <summary>成员字段修改通知上层应用按钮。</summary>
    private void MemberChanged(object? sender, PropertyChangedEventArgs e) => changed();

    /// <summary>按所属列表创建新的真实字段或方法草稿。</summary>
    [RelayCommand]
    private void Add()
    {
        string prefix = IsOperations ? "Operation_" : "Attribute_";
        int suffix = 1;
        while (Items.Any(i => i.Name == prefix + suffix)) suffix++;
        string name = prefix + suffix;
        var row = IsOperations ? new OomMemberDraftViewModel(new OomOperation { Name = name })
            : new OomMemberDraftViewModel(new OomAttribute { Name = name });
        row.PropertyChanged += MemberChanged;
        Items.Add(row);
        Selected = row;
        changed();
    }

    /// <summary>删除选中成员后就近选择下一行。</summary>
    [RelayCommand]
    private void Remove()
    {
        if (Selected is not { } row) return;
        int index = Items.IndexOf(row);
        row.PropertyChanged -= MemberChanged;
        Items.RemoveAt(index);
        Selected = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        changed();
    }

    /// <summary>调整类图和生成代码中使用的成员次序。</summary>
    [RelayCommand]
    private void Move(string direction)
    {
        if (Selected is not { } row) return;
        int from = Items.IndexOf(row), to = direction == "up" ? from - 1 : from + 1;
        if (from < 0 || to < 0 || to >= Items.Count) return;
        Items.Move(from, to);
        Selected = row;
        changed();
    }

    /// <summary>校验名称、类型与重复定义，允许同名、不同参数签名的重载操作。</summary>
    public string? Validate()
    {
        HashSet<(string, string)> seen = [];
        foreach (var row in Items)
        {
            string? error = null;
            if (string.IsNullOrWhiteSpace(row.Name)) error = IsOperations ? "操作名称不能为空。" : "属性名称不能为空。";
            else if (string.IsNullOrWhiteSpace(row.TypeName)) error = $"{row.Name} 的{TypeLabel}不能为空。";
            else if (!seen.Add((row.Name.Trim(), IsOperations
                ? string.Join(" ", (row.Detail ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : "")))
                error = IsOperations ? $"操作“{row.Name}”的参数签名重复。" : $"属性名称“{row.Name}”重复。";
            if (error != null) { Selected = row; return error; }
        }
        return null;
    }
}
