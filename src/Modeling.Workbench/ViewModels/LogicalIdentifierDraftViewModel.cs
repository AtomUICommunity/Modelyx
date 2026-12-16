using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Logical;

namespace Modeling.Workbench.ViewModels;

/// <summary>主标识或备用标识的草稿，复合属性顺序与正向转换一致。</summary>
public sealed partial class LogicalIdentifierDraftViewModel : ObservableObject
{
    private readonly LogicalIdentifier _source;

    /// <summary>以当前实体属性解析有序成员。</summary>
    public LogicalIdentifierDraftViewModel(LogicalIdentifier source, IEnumerable<LogicalAttributeDraftViewModel> attributes)
    {
        _source = source;
        _name = source.Name;
        _isPrimary = source.IsPrimary;
        foreach (string id in source.AttributeIds) Members.Add(new(id, attributes.FirstOrDefault(a => a.Id == id)));
    }

    /// <summary>标识符稳定标识。</summary>
    public string Id => _source.Id;
    /// <summary>标识符名称。</summary>
    [ObservableProperty] private string _name;
    /// <summary>是否作为实体主标识。</summary>
    [ObservableProperty] private bool _isPrimary;
    /// <summary>参与标识的属性顺序。</summary>
    public ObservableCollection<LogicalIdentifierMemberViewModel> Members { get; } = [];
    /// <summary>检测名称、主标志、成员或顺序是否变更。</summary>
    public bool HasChanges => Name != _source.Name || IsPrimary != _source.IsPrimary || !Members.Select(m => m.Id).SequenceEqual(_source.AttributeIds);
    /// <summary>生成待提交的标识符副本。</summary>
    public LogicalIdentifier ToIdentifier() => new() { Id = Id, Name = Name.Trim(), IsPrimary = IsPrimary, AttributeIds = Members.Select(m => m.Id).ToList() };
}
