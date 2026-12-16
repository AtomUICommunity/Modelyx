using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.ObjectOriented;

namespace Modeling.Workbench.ViewModels;

/// <summary>UML 分类器的独立成员草稿，字段和操作保留各自原始对象与稳定标识。</summary>
public sealed partial class OomMemberDraftViewModel : ObservableObject
{
    private readonly OomAttribute? _attribute;
    private readonly OomOperation? _operation;

    /// <summary>载入类字段或枚举值。</summary>
    public OomMemberDraftViewModel(OomAttribute attribute)
    {
        _attribute = attribute;
        _name = attribute.Name;
        _typeName = attribute.DataType;
        _detail = attribute.DefaultValue ?? "";
        _visibility = attribute.Visibility;
        _isStatic = attribute.IsStatic;
        _comment = attribute.Comment;
    }

    /// <summary>载入类或接口的操作及参数签名。</summary>
    public OomMemberDraftViewModel(OomOperation operation)
    {
        _operation = operation;
        _name = operation.Name;
        _typeName = operation.ReturnType;
        _detail = operation.ParametersSignature;
        _visibility = operation.Visibility;
        _isStatic = operation.IsStatic;
        _isAbstract = operation.IsAbstract;
        _comment = operation.Comment;
    }

    /// <summary>对象树和属性列表使用相同成员标识。</summary>
    public string Id => _attribute?.Id ?? _operation!.Id;
    /// <summary>字段名或方法名。</summary>
    [ObservableProperty] private string _name;
    /// <summary>字段类型或返回类型。</summary>
    [ObservableProperty] private string _typeName;
    /// <summary>字段的默认值或操作的参数签名。</summary>
    [ObservableProperty] private string _detail;
    /// <summary>成员的访问级别。</summary>
    [ObservableProperty] private OomVisibility _visibility;
    /// <summary>是否为静态成员。</summary>
    [ObservableProperty] private bool _isStatic;
    /// <summary>是否为抽象操作。</summary>
    [ObservableProperty] private bool _isAbstract;
    /// <summary>成员文档说明。</summary>
    [ObservableProperty] private string _comment;

    /// <summary>检出本行真实字段变化，不因切换选中行而变脏。</summary>
    public bool HasChanges => _attribute is { } a
        ? (Name, TypeName, Detail, Visibility, IsStatic, Comment) != (a.Name, a.DataType, a.DefaultValue ?? "", a.Visibility, a.IsStatic, a.Comment)
        : (Name, TypeName, Detail, Visibility, IsStatic, IsAbstract, Comment) !=
            (_operation!.Name, _operation.ReturnType, _operation.ParametersSignature, _operation.Visibility, _operation.IsStatic, _operation.IsAbstract, _operation.Comment);

    /// <summary>保留稳定标识并写入字段或枚举成员。</summary>
    public OomAttribute ToAttribute()
    {
        var result = _attribute!.Clone();
        result.Name = Name.Trim();
        result.DataType = TypeName.Trim();
        result.DefaultValue = string.IsNullOrEmpty(Detail) ? null : Detail;
        result.Visibility = Visibility;
        result.IsStatic = IsStatic;
        result.Comment = Comment ?? "";
        return result;
    }

    /// <summary>保留稳定标识并写入操作定义和参数签名。</summary>
    public OomOperation ToOperation()
    {
        var result = _operation!.Clone();
        result.Name = Name.Trim();
        result.ReturnType = TypeName.Trim();
        result.ParametersSignature = Detail?.Trim() ?? "";
        result.Visibility = Visibility;
        result.IsStatic = IsStatic;
        result.IsAbstract = IsAbstract;
        result.Comment = Comment ?? "";
        return result;
    }
}
