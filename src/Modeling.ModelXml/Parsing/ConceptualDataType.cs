using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>CDM 编辑器和画布共用原生类型名称。多个原生代码可以映射到同一跨库逻辑类型。</summary>
public sealed record ConceptualDataType(string Code, string Label)
{
    /// <summary>仅列出读写器能保存的类型。Guid 和 Json 沿用扩展标记。</summary>
    public static IReadOnlyList<ConceptualDataType> Choices { get; } =
    [
        new("I", "Integer"), new("LI", "Long integer"), new("SI", "Short integer"), new("BT", "Byte"),
        new("N", "Number"), new("DC", "Decimal"), new("MN", "Money"), new("NO", "Numeric (NO)"),
        new("F", "Float"), new("SF", "Short float"), new("LF", "Long float"),
        new("BL", "Boolean"), new("A", "Characters"), new("VA", "Variable characters"),
        new("LA", "Long characters"), new("LVA", "Long variable characters"), new("VAMAX", "Variable characters (MAX)"),
        new("MBT", "Unicode characters"), new("VMBT", "Unicode variable characters"),
        new("VMBTMAX", "Unicode variable characters (MAX)"), new("TXT", "Text"),
        new("D", "Date"), new("T", "Time"), new("DT", "Date & Time"), new("TS", "Timestamp"),
        new("BIN", "Binary"), new("VBIN", "Variable binary"), new("LBIN", "Long binary"),
        new("VBINMAX", "Variable binary (MAX)"), new("PIC", "Image"), new("BMP", "Bitmap"),
        new("OLE", "OLE"), new("GUID", "Guid"), new("JSON", "Json")
    ];

    /// <summary>向逻辑模型及物理模型传递通用类型。</summary>
    public LogicalDataType LogicalType => Code switch
    {
        "GUID" => LogicalDataType.Guid,
        "JSON" => LogicalDataType.Json,
        _ => ModelXmlDataType.Map(Code)
    };

    /// <summary>字符、二进制等类型按长度编辑，数值类型独立使用总精度。</summary>
    public bool HasLength => ModelXmlDataType.SupportsSize(Code) && !HasPrecision;
    public bool HasPrecision => Code is "N" or "DC" or "MN" or "NO" or "F";
    public bool HasScale => Code is "N" or "DC" or "MN";

    /// <summary>识别内联尺寸前的类型代码。旧数据没有原始代码时按逻辑类型选择默认项。</summary>
    public static ConceptualDataType Resolve(LogicalDataType type, string? raw)
    {
        string family = ModelXmlDataType.Parts(raw ?? "").Family;
        string code = family switch
        {
            "NUMERIC" => "N", "MONEY" => "MN", "TIME" => "T", "NCHAR" => "MBT",
            "BINARY" => "BIN", "REAL" => "SF", "TINYINT" => "BT",
            _ => family
        };
        return Choices.FirstOrDefault(t => t.Code == code && t.LogicalType == type)
            ?? Choices.First(t => t.LogicalType == type && (type is LogicalDataType.Guid or LogicalDataType.Json
                || t.Code == ModelXmlDataType.Canonical(type)));
    }

    public override string ToString() => Label;
}
