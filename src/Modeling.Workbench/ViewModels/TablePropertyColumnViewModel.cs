using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

/// <summary>表属性页的一行草稿，仅覆盖界面编辑的列属性，保留数据域、默认值和引用标识。</summary>
public sealed partial class TablePropertyColumnViewModel : ObservableObject
{
    private readonly Column _source;

    /// <summary>从原列建立独立草稿，在用户确认前禁止改动模型对象。</summary>
    /// <param name="column">打开属性页时的列定义或新建列。</param>
    public TablePropertyColumnViewModel(Column column)
    {
        _source = column;
        _name = column.DisplayName;
        _code = column.Code;
        _physicalType = column.DialectTypeOverride ?? string.Empty;
        _mandatory = !column.IsNullable;
    }

    /// <summary>列稳定标识，供属性定位、行排序和跨对象引用使用。</summary>
    public string Id => _source.Id;

    /// <summary>类型未覆写时使用的逻辑类型提示。</summary>
    public string DefaultType => _source.LogicalType + (_source.Length is { } size ? $"({size})"
        : _source.Precision is { } p ? $"({p},{_source.Scale ?? 0})" : "");

    /// <summary>业务名称。</summary>
    [ObservableProperty] private string _name;
    /// <summary>数据库列代码。</summary>
    [ObservableProperty] private string _code;
    /// <summary>可选原生类型表达式，留空则继续使用模型的逻辑类型和长度。</summary>
    [ObservableProperty] private string _physicalType;
    /// <summary>此列是否要求值非空。</summary>
    [ObservableProperty] private bool _mandatory;
    /// <summary>源文件列页 P 标记，在同一表属性草稿中与主键页双向联动。</summary>
    [ObservableProperty] private bool _isPrimary;

    /// <summary>返回草稿是否修改了源列的可编辑属性。</summary>
    public bool HasChanges => Name != _source.DisplayName || Code != _source.Code
        || PhysicalType != (_source.DialectTypeOverride ?? string.Empty) || Mandatory == _source.IsNullable;

    /// <summary>复制原列并写入草稿值，保留未在本属性页编辑的字段。</summary>
    /// <returns>可以安全写入文档副本的列定义。</returns>
    public Column ToColumn()
    {
        Column column = _source.Clone();
        column.DisplayName = Name.Trim();
        column.Code = Code.Trim();
        column.DialectTypeOverride = string.IsNullOrWhiteSpace(PhysicalType) ? null : PhysicalType.Trim();
        column.IsNullable = !Mandatory;
        return column;
    }
}
