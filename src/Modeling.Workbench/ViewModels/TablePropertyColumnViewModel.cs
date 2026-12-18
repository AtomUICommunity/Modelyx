using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;
using Modeling.Domain.Conceptual;
using Modeling.ModelXml.Parsing;
using Modeling.Database.Dialects;
using Modeling.Application.Validation;

namespace Modeling.Workbench.ViewModels;

/// <summary>表属性页的一行草稿，仅覆盖界面编辑的列属性，保留数据域、默认值和引用标识。</summary>
public sealed partial class TablePropertyColumnViewModel : ObservableObject
{
    private readonly Column _source;

    /// <summary>从原列建立独立草稿，在用户确认前禁止改动模型对象。</summary>
    /// <param name="column">打开属性页时的列定义或新建列。</param>
    public TablePropertyColumnViewModel(Column column, Modeling.Domain.Shared.DatabaseDialectKind dialect = Modeling.Domain.Shared.DatabaseDialectKind.SqlServer)
    {
        _source = column;
        Dialect = dialect;
        _name = column.DisplayName;
        _code = column.Code;
        _physicalType = column.DialectTypeOverride ?? string.Empty;
        _mandatory = !column.IsNullable;
    }

    /// <summary>列稳定标识，供属性定位、行排序和跨对象引用使用。</summary>
    public string Id => _source.Id;

    /// <summary>类型未覆写时使用的逻辑类型提示。</summary>
    private static readonly DdlGeneratorRegistry Types = new(new ModelValidator());
    internal DatabaseDialectKind Dialect { get; }
    private Column? _selected;
    public string DefaultType => Types.FormatColumnType(Dialect, _selected ?? _source);

    internal ConceptualAttributeDraftViewModel CreateEditor()
    {
        var column = _selected ?? _source;
        var raw = column.ConceptualType ?? (column.PreferNumeric ? "N" : null);
        var type = column.LogicalType;
        var length = column.Length;
        var precision = column.Precision;
        var scale = column.Scale;
        // 原生 PDM 可能只保留物理声明。识别常见覆写，避免 MAX 或 numeric 被重置。
        var match = System.Text.RegularExpressions.Regex.Match(PhysicalType.Trim().ToUpperInvariant(),
            @"^([A-Z]+)\s*(?:\(\s*(MAX|[0-9]+)\s*(?:,\s*([0-9]+)\s*)?\))?$");
        string? family = PhysicalType.Trim().Equals("double precision", StringComparison.OrdinalIgnoreCase) ? "LF" : match.Groups[1].Value switch
        {
            "NUMERIC" => "N", "DECIMAL" => "DC", "VARCHAR" => "VA", "NVARCHAR" => "VMBT",
            "CHAR" => "A", "NCHAR" => "MBT", "BINARY" => "BIN", "VARBINARY" => "VBIN",
            "INT" => "I", "BIGINT" => "LI", "SMALLINT" => "SI", "TINYINT" => "BT",
            "DATETIME" => "DT", "DATE" => "D", "TIME" => "T", "TIMESTAMP" => "TS",
            "TEXT" => "TXT", "MONEY" => "MN", "REAL" => "SF", "FLOAT" => "F",
            "IMAGE" => "PIC", "BIT" => "BL", "UNIQUEIDENTIFIER" => "GUID", _ => null
        };
        if (family != null)
        {
            var choice = ConceptualDataType.Choices.Single(t => t.Code == family);
            type = choice.LogicalType;
            raw = family + (choice.SupportsMax && match.Groups[2].Value == "MAX" ? "max" : "");
            int? size = int.TryParse(match.Groups[2].Value, out var n) ? n : null;
            length = choice.HasLength ? size : null;
            precision = choice.HasPrecision ? size : null;
            scale = choice.HasScale && int.TryParse(match.Groups[3].Value, out var s) ? s : null;
        }
        if (column.IsIdentity && type == LogicalDataType.Decimal) raw = "NO";
        if (raw == "NO" && !column.IsIdentity) raw = "N";
        return new(new(), new DataItem { LogicalType = type, RawDataType = raw, Length = length, Precision = precision, Scale = scale });
    }

    internal void SelectType(DataItem item)
    {
        _selected = _source.Clone();
        _selected.DialectTypeOverride = null;
        _selected.DialectTypeOverrides.Remove(Dialect);
        _selected.ApplyStandardType(item.LogicalType, item.RawDataType, item.Length, item.Precision, item.Scale, Dialect);
        if (_selected.IsIdentity) Mandatory = true;
        PhysicalType = "";
        OnPropertyChanged(nameof(DefaultType));
    }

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
    public bool HasChanges => _selected != null || Name != _source.DisplayName || Code != _source.Code
        || PhysicalType != (_source.DialectTypeOverride ?? string.Empty) || Mandatory == _source.IsNullable;

    /// <summary>复制原列并写入草稿值，保留未在本属性页编辑的字段。</summary>
    /// <returns>可以安全写入文档副本的列定义。</returns>
    public Column ToColumn()
    {
        Column column = (_selected ?? _source).Clone();
        column.DisplayName = Name.Trim();
        column.Code = Code.Trim();
        column.DialectTypeOverride = string.IsNullOrWhiteSpace(PhysicalType) ? null : PhysicalType.Trim();
        column.IsNullable = !Mandatory && !column.IsIdentity;
        return column;
    }
}
