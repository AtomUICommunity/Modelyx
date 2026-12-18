using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>转换 CDM/LDM 的通用类型代码。源文件数值类型用 Length 表示总精度、Precision 表示小数位。</summary>
internal sealed partial record ModelXmlDataType(LogicalDataType Type, int? Length, int? Precision, int? Scale, string? Raw)
{
    private static readonly XNamespace A = PdmXmlNamespaces.AttributeNs;

    /// <summary>读取源文件的内联尺寸及单独属性；旧版 AtomPD 的枚举名沿用旧 Length、Precision、Scale 含义。</summary>
    public static ModelXmlDataType Read(XElement element)
    {
        string? raw = PdmXmlNamespaces.GetAttributeText(element, "DataType");
        int? length = Number(PdmXmlNamespaces.GetAttributeText(element, "Length"));
        int? precision = Number(PdmXmlNamespaces.GetAttributeText(element, "Precision"));
        int? scale = Number(PdmXmlNamespaces.GetAttributeText(element, "Scale"));
        if (raw == null || raw.Length == 0) return new(LogicalDataType.NVarChar, length, precision, scale, "<UNDEF>");
        if (char.IsLetter(raw[0]) && Enum.TryParse<LogicalDataType>(raw, true, out var legacy) && Enum.IsDefined(legacy))
            return new(legacy, length, precision, scale, null);

        var (family, size, decimals) = Parts(raw);
        // SQL Server 的通用类型表没有 UUID/JSON，导出使用源文件通用字符类型，同时保留工作台的语义。
        string? logical = PdmXmlNamespaces.GetAttributeText(element, "AtomPD.LogicalType");
        if (logical == "Guid" && family == "VA") return new(LogicalDataType.Guid, length, null, null, null);
        if (logical == "Json" && family == "TXT") return new(LogicalDataType.Json, length, null, null, null);
        var type = Map(family);
        if (ConceptualDataType.IsMax(raw)) return new(type, null, null, null, raw);
        if (type == LogicalDataType.Decimal)
            return new(type, null, length ?? size, scale ?? precision ?? decimals, raw);
        if (type == LogicalDataType.Double)
            return new(type, null, length ?? size, null, raw);
        return new(type, length ?? size, null, null, raw);
    }

    /// <summary>工作台总精度与小数位在 XML 中写成 N/DC/MN 的内联尺寸和配套的 Length、Precision。</summary>
    public static IEnumerable<XElement> Write(LogicalDataType type, int? length, int? precision, int? scale, string? raw)
    {
        if (raw == "<UNDEF>" && type == LogicalDataType.NVarChar) yield break;
        if (type == LogicalDataType.NVarChar && !string.IsNullOrEmpty(raw) && ConceptualDataType.Resolve(type, raw).IsCustom)
        {
            yield return new XElement(A + "DataType", raw);
            if (length.HasValue) yield return new XElement(A + "Length", length.Value);
            yield break;
        }
        var (oldFamily, oldSize, oldScale) = Parts(raw ?? "");
        bool reuse = !string.IsNullOrWhiteSpace(raw) && Map(oldFamily) == type;
        string family = reuse ? oldFamily : Canonical(type);
        int? size = type is LogicalDataType.Decimal or LogicalDataType.Double ? precision ?? length : length;
        int? decimals = type == LogicalDataType.Decimal ? scale : null;
        string code;
        // 对没有改动的原始代码（含未知用户自定义类型）留用拼写，尺寸编辑后保留能表达该尺寸的原家族。
        if (reuse && size == oldSize && decimals == oldScale)
            code = raw!;
        else
        {
            if (size.HasValue) family = SizedFamily(family);
            if (family == "NO") decimals = null;

            string suffix = SupportsSize(family) && size.HasValue
                ? size.Value.ToString(CultureInfo.InvariantCulture) + (decimals.HasValue && family is ("N" or "DC" or "MN")
                    ? "," + decimals.Value.ToString(CultureInfo.InvariantCulture) : "")
                : "";
            code = family + suffix;
        }
        if (type == LogicalDataType.Guid && !size.HasValue) code = "VA36";
        yield return new XElement(A + "DataType", code);
        if (size.HasValue) yield return new XElement(A + "Length", size.Value);
        if (decimals.HasValue) yield return new XElement(A + "Precision", decimals.Value);
        if (type is LogicalDataType.Guid or LogicalDataType.Json) yield return new XElement(A + "AtomPD.LogicalType", type.ToString());
    }

    /// <summary>类型家族取自源文件 SQL Server 2017 资源文件的通用映射。领域没有一一对应的细分由 Raw 保留。</summary>
    internal static LogicalDataType Map(string family) => family switch
    {
        "I" or "INT" => LogicalDataType.Integer, "LI" or "BIGINT" => LogicalDataType.BigInteger,
        "SI" or "BT" or "SMALLINT" or "TINYINT" => LogicalDataType.SmallInteger,
        "N" or "DC" or "MN" or "NO" or "NUMERIC" or "DECIMAL" or "DEC" or "MONEY" => LogicalDataType.Decimal,
        "SF" or "F" or "LF" or "REAL" or "FLOAT" or "DOUBLE" => LogicalDataType.Double,
        "BL" or "BOOL" or "BIT" => LogicalDataType.Boolean,
        "A" or "CHAR" => LogicalDataType.Char, "VA" or "LA" or "LVA" or "VAMAX" or "VARCHAR" => LogicalDataType.VarChar,
        "IVL" or "TXT" or "TEXT" => LogicalDataType.Text, "D" or "DATE" => LogicalDataType.Date,
        "T" or "DT" or "DATETIME" or "TIME" => LogicalDataType.DateTime, "TS" or "TIMESTAMP" => LogicalDataType.Timestamp,
        "BIN" or "LBIN" or "VBIN" or "VBINMAX" or "PIC" or "BMP" or "OLE" or "BINARY" or "VARBINARY" => LogicalDataType.Binary,
        "MBT" or "VMBT" or "VMBTMAX" or "NCHAR" or "NVARCHAR" => LogicalDataType.NVarChar,
        _ => LogicalDataType.NVarChar
    };

    internal static string Canonical(LogicalDataType type) => type switch
    {
        LogicalDataType.Integer => "I", LogicalDataType.BigInteger => "LI", LogicalDataType.SmallInteger => "SI",
        LogicalDataType.Decimal => "DC", LogicalDataType.Double => "F", LogicalDataType.Boolean => "BL",
        LogicalDataType.VarChar or LogicalDataType.Guid => "VA", LogicalDataType.Char => "A",
        LogicalDataType.Text or LogicalDataType.Json => "TXT", LogicalDataType.Date => "D", LogicalDataType.DateTime => "DT",
        LogicalDataType.Timestamp => "TS", LogicalDataType.Binary => "VBIN", _ => "VMBT"
    };

    internal static bool SupportsSize(string family) => family is "N" or "DC" or "MN" or "NO" or "F" or "BT"
        or "VA" or "A" or "LA" or "LVA" or "MBT" or "VMBT" or "BIN" or "LBIN" or "VBIN" or "PIC" or "BMP" or "OLE" or "TXT";

    /// <summary>可变长 MAX、短浮点和物理别名在指定新尺寸后改写为有尺寸的通用代码。</summary>
    private static string SizedFamily(string family) => family switch
    {
        "VAMAX" or "VARCHAR" => "VA", "VMBTMAX" or "NVARCHAR" => "VMBT", "VBINMAX" or "VARBINARY" => "VBIN",
        "NCHAR" => "MBT", "CHAR" => "A", "BINARY" => "BIN", "NUMERIC" => "N", "DECIMAL" or "DEC" => "DC",
        "MONEY" => "MN", "SF" or "LF" or "FLOAT" or "DOUBLE" or "REAL" => "F", _ => family
    };

    internal static (string Family, int? Size, int? Scale) Parts(string raw)
    {
        var match = TypeParts().Match(raw);
        return match.Success
            ? (match.Groups["family"].Value.ToUpperInvariant(), Number(match.Groups["size"].Value), Number(match.Groups["scale"].Value))
            : (raw.ToUpperInvariant(), null, null);
    }

    private static int? Number(string? value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : null;

    [GeneratedRegex(@"^(?<family>[A-Za-z]+)(?:\s*(?<size>\d+)(?:\s*,\s*(?<scale>\d+))?|\(\s*(?<size>\d+)\s*(?:,\s*(?<scale>\d+)\s*)?\))?$")]
    private static partial Regex TypeParts();
}
