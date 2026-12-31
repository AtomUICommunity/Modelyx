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
    /// <param name="attribute">实体中的属性绑定对象。</param>
    /// <param name="item">关联的共享数据项，引用丢失时为空。</param>
    /// <param name="isNewItem">是否为本次编辑新建的本地数据项。</param>
    /// <param name="isExplicitlyReused">是否明确通过复用入口引入（包含跨模型复用）。</param>
    /// <param name="reusedFromModel">跨模型复用时的来源模型名称。</param>
    public ConceptualAttributeDraftViewModel(
        ConceptualAttribute attribute,
        DataItem? item,
        bool isNewItem = false,
        bool isExplicitlyReused = false,
        string? reusedFromModel = null)
    {
        _attribute = attribute;
        _item = item;
        IsNewItem = isNewItem;
        IsExplicitlyReused = isExplicitlyReused;
        ReusedFromModel = reusedFromModel;
        OriginalCode = item?.Code ?? "";
        _name = item?.DisplayName ?? "";
        _code = item?.Code ?? "";
        _originalType = _selectedType = ConceptualDataType.Resolve(item?.LogicalType ?? LogicalDataType.NVarChar, item?.RawDataType);
        _customType = _originalType.IsCustom ? item?.RawDataType ?? "" : "";
        _comment = item?.Comment ?? "";
        _defaultValue = item?.DefaultValue ?? "";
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

    /// <summary>是否明确通过「复用数据项」流程引入，用于放行全局代码唯一约束。</summary>
    public bool IsExplicitlyReused { get; }

    /// <summary>跨模型复用时的来源模型名，仅用于来源追踪与提示。</summary>
    public string? ReusedFromModel { get; }

    /// <summary>加载草稿时的原始代码，用于判断用户本次是否手工修改了代码。</summary>
    public string OriginalCode { get; }

    /// <summary>原模型引用丢失，可复用另一个有效数据项修复此绑定。</summary>
    public bool IsMissing => _item is null;

    /// <summary>属性类型选择器使用原生类型列表。</summary>
    public static IReadOnlyList<ConceptualDataType> Types => ConceptualDataType.Choices;

    /// <summary>行在当前实体属性列表中的 1 基序号。</summary>
    [ObservableProperty] private int _rowNumber;

    /// <summary>当前行是否处于校验失败高亮状态。</summary>
    [ObservableProperty] private bool _hasValidationError;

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
            NotifySpecChanged();
        }
    }

    /// <summary>当前类型是否支持长度或精度参数，用于决定行内规格输入框是否可编辑。</summary>
    public bool HasSpec => SelectedType.HasLength || SelectedType.HasPrecision || SelectedType.IsCustom;

    /// <summary>行内规格列输入提示文本。</summary>
    public string SpecPlaceholder => SelectedType.IsCustom ? "自定义类型"
        : SelectedType.HasLength ? (SelectedType.SupportsMax ? "如 64 / MAX" : "如 64")
        : SelectedType.HasPrecision ? (SelectedType.HasScale ? "如 18,2" : "如 18")
        : "—";

    /// <summary>行内紧凑规格编辑文本：字符/二进制显示长度或 MAX，数值显示精度或 精度,小数位。</summary>
    public string SpecText
    {
        get
        {
            if (SelectedType.IsCustom) return CustomType;
            if (SelectedType.HasLength) return IsMax ? "MAX" : Length;
            if (SelectedType.HasPrecision)
            {
                string prec = Precision.Trim();
                string scale = Scale.Trim();
                if (SelectedType.HasScale && scale.Length > 0) return $"{prec},{scale}";
                return prec;
            }
            return "";
        }
        set
        {
            string text = value?.Trim() ?? "";
            if (SelectedType.IsCustom)
            {
                CustomType = text;
            }
            else if (SelectedType.HasLength)
            {
                if (string.Equals(text, "MAX", StringComparison.OrdinalIgnoreCase) && SelectedType.SupportsMax)
                    Length = "MAX";
                else
                    Length = text;
            }
            else if (SelectedType.HasPrecision)
            {
                int comma = text.IndexOfAny([',', '，']);
                if (comma >= 0 && SelectedType.HasScale)
                {
                    Precision = text[..comma].Trim();
                    Scale = text[(comma + 1)..].Trim();
                }
                else
                {
                    Precision = text;
                    if (SelectedType.HasScale) Scale = "";
                }
            }
            NotifySpecChanged();
        }
    }

    /// <summary>数据项业务注释。</summary>
    [ObservableProperty] private string _comment;

    /// <summary>共享数据项的默认值表达式，清空后在应用草稿时移除原生默认值。</summary>
    [ObservableProperty] private string _defaultValue;

    /// <summary>Other 仅接受自定义类型标识符，原文件中的未知声明仍按原样保留。</summary>
    [ObservableProperty] private string _customType;

    partial void OnCustomTypeChanged(string value) => NotifySpecChanged();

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

    partial void OnLengthChanged(string value)
    {
        OnPropertyChanged(nameof(IsMax));
        NotifySpecChanged();
    }

    /// <summary>可选字符串或二进制长度，保留未通过验证的输入。</summary>
    [ObservableProperty] private string _length;

    /// <summary>可选数值精度。</summary>
    [ObservableProperty] private string _precision;

    partial void OnPrecisionChanged(string value) => NotifySpecChanged();

    /// <summary>可选小数位数。</summary>
    [ObservableProperty] private string _scale;

    partial void OnScaleChanged(string value) => NotifySpecChanged();

    /// <summary>当前实体中是否必须填写该属性。</summary>
    [ObservableProperty] private bool _isMandatory;

    /// <summary>是否构成实体的主标识，可与多行共同形成复合主标识。</summary>
    [ObservableProperty] private bool _isPrimaryIdentifier;

    /// <summary>默认同名同码且新名称为 ASCII 标识符时同步代码；输入中文业务名时不把物理代码覆盖成中文。</summary>
    partial void OnNameChanged(string? oldValue, string newValue)
    {
        if (Code == oldValue && IsIdentifierLike(newValue)) Code = newValue;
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
        || (SelectedType.IsCustom && CustomType != _item.RawDataType) || Comment != _item.Comment
        || DefaultValue != (_item.DefaultValue ?? "") || SelectedType != _originalType || Length != OriginalLength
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
        item.DefaultValue = DefaultValue;
        return item;
    }

    /// <summary>复用另一数据项后使用原属性的稳定标识和本地标记。</summary>
    /// <param name="item">要绑定的目标数据项。</param>
    /// <param name="isNewItem">跨模型复用克隆为本地数据项时为 <c>true</c>。</param>
    /// <param name="reusedFromModel">跨模型复用时的来源模型名。</param>
    /// <returns>重新绑定后的属性草稿行。</returns>
    public ConceptualAttributeDraftViewModel Rebind(DataItem item, bool isNewItem = false, string? reusedFromModel = null)
    {
        var attribute = ToAttribute();
        attribute.DataItemId = item.Id;
        return new(attribute, item, isNewItem: isNewItem, isExplicitlyReused: true, reusedFromModel: reusedFromModel);
    }

    /// <summary>通知规格编辑文本与占位符刷新，保持表格列与详情卡片实时联动。</summary>
    private void NotifySpecChanged()
    {
        OnPropertyChanged(nameof(HasSpec));
        OnPropertyChanged(nameof(SpecPlaceholder));
        OnPropertyChanged(nameof(SpecText));
    }

    /// <summary>判断文本是否由纯 ASCII 字母、数字、下划线或空白构成，避免中文业务名覆盖物理代码。</summary>
    private static bool IsIdentifierLike(string? text)
    {
        if (string.IsNullOrEmpty(text)) return true;
        foreach (char ch in text)
        {
            if (ch > 127) return false;
        }
        return true;
    }

    private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
    private static bool ValidNumber(string? text, int minimum) => string.IsNullOrWhiteSpace(text) ||
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= minimum;
    private static int? ToNumber(string? text) => string.IsNullOrWhiteSpace(text) ? null : int.Parse(text.Trim(), CultureInfo.InvariantCulture);
}
