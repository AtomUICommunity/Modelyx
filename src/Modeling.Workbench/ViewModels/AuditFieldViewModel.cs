using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Shared;
using Modeling.Workbench.Services.AuditFields;
using System.Globalization;

namespace Modeling.Workbench.ViewModels;

/// <summary>物理模型生成向导中一行可编辑的公共审计字段。</summary>
public sealed partial class AuditFieldViewModel : ObservableObject
{
    /// <summary>用于跟踪改名或改代码后的同一字段，和物理列代码相互独立。</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    /// <summary>业务名称，生成时写入物理列显示名。</summary>
    [ObservableProperty] private string _name = "";
    /// <summary>物理字段代码，生成时按大小写不敏感匹配已有字段。</summary>
    [ObservableProperty] private string _code = "";
    /// <summary>目标数据库使用其方言映射的字段类型。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SupportsLength)), NotifyPropertyChangedFor(nameof(TypeLabel))]
    private LogicalDataType _type = LogicalDataType.NVarChar;
    /// <summary>文本输入保留未完成的数字，保存时校验长度；空值采用类型默认长度。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TypeLabel))] private string _lengthText = "";
    /// <summary>必填状态映射为物理列 NOT NULL。</summary>
    [ObservableProperty] private bool _isRequired;
    /// <summary>仅本次生成选择使用此字段，勾选状态不写入字段库。</summary>
    [ObservableProperty] private bool _isSelected;
    /// <summary>字段库可用的工作台逻辑类型。</summary>
    public IReadOnlyList<LogicalDataType> TypeChoices { get; } = Enum.GetValues<LogicalDataType>();
    /// <summary>具有可编辑字符长度的文本类型。</summary>
    public bool SupportsLength => Type is LogicalDataType.NVarChar or LogicalDataType.VarChar or LogicalDataType.Char;
    /// <summary>生成向导的类型摘要，含字符串长度。</summary>
    public string TypeLabel => SupportsLength ? $"{Type}({(string.IsNullOrWhiteSpace(LengthText) ? "64" : LengthText)})" : Type.ToString();

    /// <summary>构造独立可编辑行，保存或勾选前不改变共享定义。</summary>
    public static AuditFieldViewModel FromDefinition(AuditFieldDefinition field) => new()
    {
        Id = field.Id, Name = field.Name, Code = field.Code, Type = field.Type, IsRequired = !field.IsNullable,
        LengthText = field.Length?.ToString(CultureInfo.InvariantCulture) ?? ""
    };

    /// <summary>将表单输入转换为字段库定义，拒绝非法长度，返回可直接展示的中文错误。</summary>
    public AuditFieldDefinition ToDefinition()
    {
        int? length = null;
        if (SupportsLength && !string.IsNullOrWhiteSpace(LengthText))
        {
            if (!int.TryParse(LengthText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0)
                throw new ArgumentException($"“{Name}”的长度必须是正整数。");
            length = value;
        }
        return new AuditFieldDefinition(Id, Name?.Trim() ?? "", Code?.Trim() ?? "", Type, !IsRequired, length);
    }
}
