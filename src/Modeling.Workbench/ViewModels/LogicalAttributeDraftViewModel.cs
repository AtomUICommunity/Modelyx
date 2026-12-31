using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Logical;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>逻辑属性草稿。主标识标记由实际标识符成员清单驱动。</summary>
public sealed partial class LogicalAttributeDraftViewModel : ObservableObject
{
    private readonly LogicalAttribute _source;

    /// <summary>拷贝属性可编辑字段，保留模型中使用的属性标识。</summary>
    public LogicalAttributeDraftViewModel(LogicalAttribute source)
    {
        _source = source;
        _name = source.DisplayName;
        _code = source.Code;
        _type = source.LogicalType;
        _length = Format(source.Length);
        _precision = Format(source.Precision);
        _scale = Format(source.Scale);
        _mandatory = source.IsMandatory;
        _comment = source.Comment;
        _defaultValue = source.DefaultValue ?? "";
    }

    /// <summary>标识符引用的逻辑属性稳定标识。</summary>
    public string Id => _source.Id;
    /// <summary>属性业务名。</summary>
    [ObservableProperty] private string _name;
    /// <summary>属性代码。</summary>
    [ObservableProperty] private string _code;
    /// <summary>逻辑数据类型。</summary>
    [ObservableProperty] private LogicalDataType _type;
    /// <summary>可空长度的编辑文本。</summary>
    [ObservableProperty] private string _length;
    /// <summary>可空精度的编辑文本。</summary>
    [ObservableProperty] private string _precision;
    /// <summary>可空小数位数的编辑文本。</summary>
    [ObservableProperty] private string _scale;
    /// <summary>是否为必填属性。</summary>
    [ObservableProperty] private bool _mandatory;
    /// <summary>与主标识的成员关系双向同步。</summary>
    [ObservableProperty] private bool _isPrimary;
    /// <summary>业务说明。</summary>
    [ObservableProperty] private string _comment;

    /// <summary>逻辑属性的默认值表达式，清空后在应用草稿时移除原生默认值。</summary>
    [ObservableProperty] private string _defaultValue;
    /// <summary>判断属性字段是否发生变化，标识符的成员关系另行比较。</summary>
    public bool HasChanges => DefaultValue != (_source.DefaultValue ?? "")
        || (Name, Code, Type, Mandatory, Comment, Length, Precision, Scale) !=
        (_source.DisplayName, _source.Code, _source.LogicalType, _source.IsMandatory, _source.Comment,
        Format(_source.Length), Format(_source.Precision), Format(_source.Scale));

    /// <summary>保持初始同名同码的属性同步，允许用户单独改代码。</summary>
    partial void OnNameChanged(string? oldValue, string newValue) { if (Code == oldValue) Code = newValue; }

    /// <summary>验证必填字段和数值约束并保留原始输入。</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Code)) return "属性名称和代码不能为空。";
        if (!Valid(Length, 1) || !Valid(Precision, 1) || !Valid(Scale, 0)) return $"属性“{Code}”的长度和精度须为正整数，小数位数须为非负整数。";
        if (Parse(Scale) is { } s && Parse(Precision) is { } p && s > p) return $"属性“{Code}”的小数位数超过精度。";
        return null;
    }

    /// <summary>生成逻辑属性，沿用标识以保留其他对象的引用。</summary>
    public LogicalAttribute ToAttribute()
    {
        var result = _source.Clone();
        result.DisplayName = Name.Trim();
        result.Code = Code.Trim();
        result.LogicalType = Type;
        result.Length = Parse(Length);
        result.Precision = Parse(Precision);
        result.Scale = Parse(Scale);
        result.Comment = Comment ?? "";
        result.DefaultValue = DefaultValue;
        result.IsMandatory = Mandatory;
        return result;
    }

    private static string Format(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
    private static bool Valid(string? value, int minimum) => string.IsNullOrWhiteSpace(value) ||
        int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= minimum;
    private static int? Parse(string? value) => string.IsNullOrWhiteSpace(value) ? null : int.Parse(value.Trim(), CultureInfo.InvariantCulture);
}
