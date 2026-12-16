using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>同一物理类型可代表不同逻辑类型；处理指令只为这种列、域或显式覆写记录 AtomPD 信息。</summary>
internal sealed record PdmPhysicalTypeHint(LogicalDataType Type, int? Length, int? Precision, int? Scale, bool OverridesType)
{
    private const string Target = "AtomPD-PhysicalType";

    /// <summary>原生声明可还原完整属性时省略提示，手工改过物理声明的旧提示自动失效。</summary>
    public void Write(XElement element, DatabaseDialectKind dialect)
    {
        var inferred = PdmTwoPassImporter.MapPdmDataType(Text(element, "DataType"), Number(element, "Length"), Number(element, "Precision"), dialect);
        if (!OverridesType && !inferred.IsLossy && inferred.Type == Type && inferred.Length == Length && inferred.Precision == Precision && inferred.Scale == Scale)
            return;
        element.Add(new XProcessingInstruction(Target, FormattableString.Invariant($"{Fingerprint(element, dialect)}|{Type}|{Length}|{Precision}|{Scale}|{(OverridesType ? 1 : 0)}")));
    }

    /// <summary>只采信与当前 DBMS、原始列类型和两个原生精度参数一致的有效提示。</summary>
    public static PdmPhysicalTypeHint? Read(XElement element, DatabaseDialectKind dialect)
    {
        string[]? parts = element.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(p => p.Target == Target)?.Data.Split('|');
        if (parts?.Length != 6 || parts[0] != Fingerprint(element, dialect) || !Enum.TryParse<LogicalDataType>(parts[1], out var type)
            || !Enum.IsDefined(type) || !OptionalNumber(parts[2], out var length) || !OptionalNumber(parts[3], out var precision)
            || !OptionalNumber(parts[4], out var scale) || parts[5] is not ("0" or "1")) return null;
        return new(type, length, precision, scale, parts[5] == "1");
    }

    private static string Text(XElement element, string name) => PdmXmlNamespaces.GetAttributeText(element, name)?.Trim() ?? "";
    private static int? Number(XElement element, string name) => OptionalNumber(Text(element, name), out var value) ? value : null;
    private static bool OptionalNumber(string text, out int? value)
    {
        value = null;
        if (text.Length == 0) return true;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)) return false;
        value = parsed;
        return true;
    }

    /// <summary>不将原始专属类型嵌入指令文本，保证包含引号或特殊字符的合法类型同样能往返。</summary>
    private static string Fingerprint(XElement element, DatabaseDialectKind dialect) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', dialect.ToString(), Text(element, "DataType"), Text(element, "Length"), Text(element, "Precision")))));
}
