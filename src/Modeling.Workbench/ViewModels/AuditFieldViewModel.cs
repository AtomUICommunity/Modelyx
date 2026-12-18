using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Shared;
using Modeling.Workbench.Services.AuditFields;
using Modeling.Domain.Conceptual;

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
    /// <summary>必填状态映射为物理列 NOT NULL。</summary>
    [ObservableProperty] private bool _isRequired;
    /// <summary>仅本次生成选择使用此字段，勾选状态不写入字段库。</summary>
    [ObservableProperty] private bool _isSelected;
    public ConceptualAttributeDraftViewModel Editor { get; }
    public AuditFieldViewModel() : this(new DataItem { LogicalType = LogicalDataType.NVarChar }) { }

    private AuditFieldViewModel(DataItem item)
    {
        Editor = new(new(), item);
        Editor.PropertyChanged += (_, _) => OnPropertyChanged(nameof(TypeLabel));
    }

    public string TypeLabel
    {
        get
        {
            var t = Editor.SelectedType;
            var length = Editor.Length;
            if (string.IsNullOrWhiteSpace(length) && t.LogicalType is LogicalDataType.Char or LogicalDataType.VarChar or LogicalDataType.NVarChar)
                length = "64";
            if (t.IsCustom) return Editor.CustomType;
            if (t.HasLength && length.Length > 0) return $"{t.Label} ({length})";
            if (t.HasPrecision && !string.IsNullOrWhiteSpace(Editor.Precision))
            {
                var scale = t.HasScale && !string.IsNullOrWhiteSpace(Editor.Scale) ? ", " + Editor.Scale.Trim() : "";
                return $"{t.Label} ({Editor.Precision.Trim()}{scale})";
            }
            return t.Label;
        }
    }

    public static AuditFieldViewModel FromDefinition(AuditFieldDefinition field) => new(new DataItem
    {
        LogicalType = field.Type, RawDataType = field.RawDataType, Length = field.Length,
        Precision = field.Precision, Scale = field.Scale
    }) { Id = field.Id, Name = field.Name, Code = field.Code, IsRequired = !field.IsNullable };

    public AuditFieldDefinition ToDefinition()
    {
        Editor.Name = Name;
        Editor.Code = Code;
        if (Editor.Validate() is { } error) throw new ArgumentException(error);
        var item = Editor.ToDataItem();
        return new(Id, item.DisplayName, item.Code, item.LogicalType, !IsRequired && Editor.SelectedType.Code != "NO",
            item.Length, item.RawDataType, item.Precision, item.Scale);
    }
}
