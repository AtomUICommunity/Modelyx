using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>CDM 编辑器和画布共用原生类型名称。多个原生代码可以映射到同一跨库逻辑类型。</summary>
public sealed record ConceptualDataType(string Code, string Label)
{
    /// <summary>仅列出读写器能保存的类型。Guid 和 Json 沿用扩展标记。</summary>
    public static IReadOnlyList<ConceptualDataType> Choices { get; } =
    [
        new("I", "Integer"), new("SI", "Short integer"), new("LI", "Long integer"), new("BT", "Byte"),
        new("N", "Number"), new("DC", "Decimal"),
        new("F", "Float"), new("SF", "Short float"), new("LF", "Long float"),
        new("MN", "Money"), new("NO", "Serial"), new("BL", "Boolean"), new("A", "Characters"), new("VA", "Variable characters"),
        new("LA", "Long characters"), new("LVA", "Long variable characters"),
        new("MBT", "Multibyte (Unicode)"), new("VMBT", "Variable multibyte (Unicode)"),
        new("TXT", "Text"),
        new("D", "Date"), new("T", "Time"), new("DT", "Date & Time"), new("TS", "Timestamp"), new("IVL", "Interval (DBMS)"),
        new("BIN", "Binary"), new("VBIN", "Variable binary"), new("LBIN", "Long binary"),
        new("PIC", "Image"), new("BMP", "Bitmap"),
        new("OLE", "OLE"), new("OTHER", "Other"), new("<UNDEF>", "Undefined"), new("GUID", "Guid (Modelyx)"), new("JSON", "Json (Modelyx)")
    ];

    /// <summary>向逻辑模型及物理模型传递通用类型。</summary>
    public LogicalDataType LogicalType => Code switch
    {
        "GUID" => LogicalDataType.Guid,
        "JSON" => LogicalDataType.Json,
        _ => ModelXmlDataType.Map(Code)
    };

    /// <summary>字符、二进制等类型按长度编辑，数值类型独立使用总精度。</summary>
    public bool HasLength => Code != "BT" && ModelXmlDataType.SupportsSize(Code) && !HasPrecision;
    public bool HasPrecision => Code is "N" or "DC" or "MN" or "NO" or "F";
    public bool IsCustom => Code == "OTHER";

    /// <summary>限制为一个或两个标识符，避免把 SQL 片段当成数据类型。</summary>
    public static bool ValidCustomName(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name, @"^[a-zA-Z_][a-zA-Z_0-9]{0,127}(\.[a-zA-Z_][a-zA-Z_0-9]{0,127})?\z")
        && Resolve(LogicalDataType.NVarChar, name).IsCustom
        && ModelXmlDataType.Map(ModelXmlDataType.Parts(name).Family) == LogicalDataType.NVarChar
        && !Enum.TryParse<LogicalDataType>(name, true, out _);

    public bool SupportsMax => Code is "VA" or "VMBT" or "VBIN";

    /// <summary>MAX 是变长类型的尺寸，保留原文件的大小写形式。</summary>
    public static bool IsMax(string? raw) => raw?.Trim().ToUpperInvariant() is "VAMAX" or "VMBTMAX" or "VBINMAX";

    public bool HasScale => Code is "N" or "DC" or "MN";

    /// <summary>识别内联尺寸前的类型代码。旧数据没有原始代码时按逻辑类型选择默认项。</summary>
    public static ConceptualDataType Resolve(LogicalDataType type, string? raw)
    {
        string family = ModelXmlDataType.Parts(raw ?? "").Family;
        string code = family switch
        {
            "NVARCHAR" => "VMBT", "VAMAX" => "VA", "VMBTMAX" => "VMBT", "VBINMAX" => "VBIN",
            "NUMERIC" => "N", "MONEY" => "MN", "TIME" => "T", "NCHAR" => "MBT",
            "BINARY" => "BIN", "REAL" => "SF", "TINYINT" => "BT",
            _ => family
        };
        return Choices.FirstOrDefault(t => t.Code == code && t.LogicalType == type)
            ?? (type == LogicalDataType.NVarChar && !string.IsNullOrEmpty(raw) ? Choices.First(t => t.IsCustom) : null)
            ?? Choices.First(t => t.LogicalType == type && (type is LogicalDataType.Guid or LogicalDataType.Json
                || t.Code == ModelXmlDataType.Canonical(type)));
    }

    public override string ToString() => Label;
}
