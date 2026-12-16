using System.Xml.Linq;

namespace Modeling.ModelXml.Parsing;

public sealed partial class MultiModelXmlImporter
{
    /// <summary>的 Entity1 为 Object2。早期 AtomPD 文件以 Object1 为第一实体，按其导出结构兼容读取。</summary>
    private static bool LegacyErOrder(XElement model, XElement relation)
    {
        bool signed = model.Document?.Nodes().OfType<XProcessingInstruction>().Any(p => p.Target.Equals("PowerDesigner", StringComparison.OrdinalIgnoreCase)) == true;
        if (relation.Element(PdmXmlNamespaces.AttributeNs + "ObjectID") != null) return false;
        string id = (string?)relation.Attribute("Id") ?? "";
        var prefix = id.StartsWith("rel", StringComparison.Ordinal) ? 3 : id.StartsWith("lr", StringComparison.Ordinal) ? 2 : 0;
        if (prefix == 0 || !int.TryParse(id.AsSpan(prefix), out _)) return false;
        return signed ? model.Ancestors(PdmXmlNamespaces.ObjectNs + "RootObject").Any(root =>
            (string?)root.Element(PdmXmlNamespaces.AttributeNs + "SessionID") == Guid.Empty.ToString("D"))
            : (string?)model.Element(PdmXmlNamespaces.AttributeNs + "Code") is "CDM" or "LDM";
    }
}
