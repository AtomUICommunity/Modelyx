using Modeling.ModelXml.Parsing;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>实体属性的草稿。名称、代码和类型属于可复用的数据项，必填与主标识属于本实体的绑定。</summary>
public sealed partial class ConceptualAttributeDraftViewModel : ObservableObject
{
    private readonly ConceptualAttribute _attribute;
    private readonly DataItem? _item;

    /// <summary>从已有绑定或新行创建独立草稿，以稳定标识保留共享引用。</summary>
    public ConceptualAttributeDraftViewModel(ConceptualAttribute attribute, DataItem? item, bool isNewItem = false)
    {
        _attribute = attribute;
        _item = item;
        IsNewItem = isNewItem;
        _name = item?.DisplayName ?? "";
        _code = item?.Code ?? "";
        _originalType = _selectedType = ConceptualDataType.Resolve(item?.LogicalType ?? LogicalDataType.NVarChar, item?.RawDataType);
        _customType = _originalType.IsCustom ? item?.RawDataType ?? "" : "";
        _comment = item?.Comment ?? "";
        _length = OriginalLength;
        _precision = Number(item?.Precision);
        _scale = Number(item?.Scale);
        _isPrimaryIdentifier = attribute.IsPrimaryIdentifier;
        _isMandatory = attribute.IsMandatory || attribute.IsPrimaryIdentifier;
    }

    /// <summary>属性绑定在当前实体中的稳定标识。</summary>
    public string Id => _attribute.Id;
    /// <summary>属性引用的数据项标识。</summary>
    public string DataItemId => _attribute.DataItemId;
    /// <summary>新行的数据项仅在成功应用时创建。</summary>
    public bool IsNewItem { get; }
    /// <summary>原模型引用丢失，可复用另一个有效数据项修复此绑定。</summary>
    public bool IsMissing => _item is null;
    /// <summary>属性类型选择器使用原生类型列表。</summary>
    public static IReadOnlyList<ConceptualDataType> Types => ConceptualDataType.Choices;
    /// <summary>数据项业务名称。</summary>
    [ObservableProperty] private string _name;
    /// <summary>数据项代码。</summary>
    [ObservableProperty] private string _code;
    /// <summary>数据项逻辑类型。</summary>
    public LogicalDataType LogicalType
    {
        get => SelectedType.LogicalType;
        set
        {
            if (value != LogicalType) SelectedType = ConceptualDataType.Resolve(value, null);
        }
    }

    private readonly ConceptualDataType _originalType;
    private ConceptualDataType _selectedType;

    /// <summary>只在主动切换类型时清理不适用的尺寸，保留导入时的附加元数据。</summary>
    public ConceptualDataType SelectedType
    {
        get => _selectedType;
        set
        {
            if (value is null || !SetProperty(ref _selectedType, value)) return;
            OnPropertyChanged(nameof(LogicalType));
            if (!value.HasLength || (!value.SupportsMax && IsMax)) Length = "";
            OnPropertyChanged(nameof(IsMax));
            if (!value.HasPrecision) Precision = "";
            if (!value.HasScale) Scale = "";
        }
    }
    /// <summary>数据项业务注释。</summary>
    [ObservableProperty] private string _comment;
    /// <summary>Other 仅接受自定义类型标识符，原文件中的未知声明仍按原样保留。</summary>
    [ObservableProperty] private string _customType;

    private string OriginalLength => ConceptualDataType.IsMax(_item?.RawDataType) ? "MAX" : Number(_item?.Length);

    /// <summary>长度允许直接输入 MAX，也可使用复选框。</summary>
    public bool IsMax
    {
        get => string.Equals(Length?.Trim(), "MAX", StringComparison.OrdinalIgnoreCase);
        set
        {
            if (value == IsMax) return;
            Length = value ? "MAX" : "";
        }
    }

    partial void OnLengthChanged(string value) => OnPropertyChanged(nameof(IsMax));

    /// <summary>可选字符串或二进制长度，保留未通过验证的输入。</summary>
    [ObservableProperty] private string _length;
    /// <summary>可选数值精度。</summary>
    [ObservableProperty] private string _precision;
    /// <summary>可选小数位数。</summary>
    [ObservableProperty] private string _scale;
    /// <summary>当前实体中是否必须填写该属性。</summary>
    [ObservableProperty] private bool _isMandatory;
    /// <summary>是否构成实体的主标识，可与多行共同形成复合主标识。</summary>
    [ObservableProperty] private bool _isPrimaryIdentifier;

    /// <summary>默认同名同码的数据项在名称变化时同步代码；手动指定的独立代码继续保留。</summary>
    partial void OnNameChanged(string? oldValue, string newValue)
    {
        if (Code == oldValue) Code = newValue;
    }

    /// <summary>主标识按照源文件规则始终必填，取消主标识后可自行调整必填。</summary>
    partial void OnIsPrimaryIdentifierChanged(bool value)
    {
        if (value) IsMandatory = true;
    }

    /// <summary>直接通过绑定提交必填值时也维持主标识的不变量。</summary>
    partial void OnIsMandatoryChanged(bool value)
    {
        if (!value && IsPrimaryIdentifier) IsMandatory = true;
    }

    /// <summary>判断是否需要持久化独立数据项的更改。</summary>
    public bool HasItemChanges => IsNewItem || (_item != null && (Name != _item.DisplayName || Code != _item.Code
        || (SelectedType.IsCustom && CustomType != _item.RawDataType) || Comment != _item.Comment || SelectedType != _originalType || Length != OriginalLength
        || Precision != Number(_item.Precision) || Scale != Number(_item.Scale)));

    /// <summary>检测实体本地属性和共享数据项内容是否改变。</summary>
    public bool HasChanges => HasItemChanges || IsPrimaryIdentifier != _attribute.IsPrimaryIdentifier
        || IsMandatory != (_attribute.IsMandatory || _attribute.IsPrimaryIdentifier);

    /// <summary>验证属性字段；错误保留在本行内供用户修正。</summary>
    public string? Validate()
    {
        if (IsMissing) return $"属性引用的数据项“{DataItemId}”不存在。请替换引用或删除此行。";
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Code)) return "属性名称和代码不能为空。";
        if (SelectedType.IsCustom && CustomType != _item?.RawDataType &&
            !ConceptualDataType.ValidCustomName(CustomType))
            return $"属性“{Code}”请输入有效的自定义类型名，如 dbo.MyType。";
        if (IsMax ? !SelectedType.SupportsMax : !ValidNumber(Length, 1)) return $"属性“{Code}”的长度须为正整数，变长字符和变长二进制也可使用 MAX。";
        if (!ValidNumber(Precision, 1)) return $"属性“{Code}”的精度必须是正整数。";
        if (!ValidNumber(Scale, 0)) return $"属性“{Code}”的小数位数必须是非负整数。";
        if (SelectedType.HasScale && !string.IsNullOrWhiteSpace(Scale) && string.IsNullOrWhiteSpace(Precision))
            return "填写小数位时请同时填写总位数。";
        if (ToNumber(Scale) is { } scale && ToNumber(Precision) is { } precision && scale > precision)
            return $"属性“{Code}”的小数位数不能大于精度。";
        return null;
    }

    /// <summary>以原绑定为基线，保存新的标识和必填状态。</summary>
    public ConceptualAttribute ToAttribute()
    {
        var attribute = _attribute.Clone();
        attribute.IsMandatory = IsMandatory || IsPrimaryIdentifier;
        attribute.IsPrimaryIdentifier = IsPrimaryIdentifier;
        return attribute;
    }

    /// <summary>保存数据项草稿，保留来源标识等界面没有编辑的元数据。</summary>
    public DataItem ToDataItem()
    {
        var item = _item!.Clone();
        item.DisplayName = Name.Trim();
        item.Code = Code.Trim();
        item.LogicalType = LogicalType;
        if (SelectedType.IsCustom)
            item.RawDataType = CustomType.Trim();
        else if (IsMax && SelectedType.SupportsMax)
            item.RawDataType = SelectedType == _originalType && ConceptualDataType.IsMax(item.RawDataType)
                ? item.RawDataType : SelectedType.Code + "max";
        else if (SelectedType != _originalType || ConceptualDataType.IsMax(item.RawDataType))
            item.RawDataType = LogicalType is LogicalDataType.Guid or LogicalDataType.Json ? null : SelectedType.Code;
        item.Length = IsMax ? null : ToNumber(Length);
        item.Precision = ToNumber(Precision);
        item.Scale = ToNumber(Scale);
        item.Comment = Comment ?? "";
        return item;
    }

    /// <summary>复用另一数据项后使用原属性的稳定标识和本地标记。</summary>
    public ConceptualAttributeDraftViewModel Rebind(DataItem item)
    {
        var attribute = ToAttribute();
        attribute.DataItemId = item.Id;
        return new(attribute, item);
    }

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
    private static bool ValidNumber(string? text, int minimum) => string.IsNullOrWhiteSpace(text) ||
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= minimum;
    private static int? ToNumber(string? text) => string.IsNullOrWhiteSpace(text) ? null : int.Parse(text.Trim(), CultureInfo.InvariantCulture);
}
