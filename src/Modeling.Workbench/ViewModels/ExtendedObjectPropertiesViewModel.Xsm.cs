using System.Xml;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.XmlSchema;

namespace Modeling.Workbench.ViewModels;

public sealed partial class ExtendedObjectPropertiesViewModel
{
    private static string XsmKindName(XsmNodeKind kind) => kind switch
    {
        XsmNodeKind.Element => "元素", XsmNodeKind.Attribute => "属性", XsmNodeKind.SimpleType => "简单类型", XsmNodeKind.ComplexType => "复杂类型",
        XsmNodeKind.Group => "元素组", XsmNodeKind.AttributeGroup => "属性组", XsmNodeKind.GroupParticle => "组合器", XsmNodeKind.Any => "元素通配符", _ => "属性通配符"
    };

    private static DiagramSymbolKind XsmNativeSymbol(XsmNodeKind kind) => kind switch
    {
        XsmNodeKind.Attribute => DiagramSymbolKind.XsmAttribute, XsmNodeKind.SimpleType => DiagramSymbolKind.XsmSimpleType,
        XsmNodeKind.ComplexType => DiagramSymbolKind.XsmComplexType, XsmNodeKind.Group => DiagramSymbolKind.XsmGroup,
        XsmNodeKind.GroupParticle => DiagramSymbolKind.XsmGroupParticle, XsmNodeKind.AttributeGroup => DiagramSymbolKind.XsmAttributeGroup,
        XsmNodeKind.Any or XsmNodeKind.AnyAttribute => DiagramSymbolKind.XsmAny, _ => DiagramSymbolKind.XsmElement
    };

    private static bool CanContainXsm(XsmNodeKind parent, XsmNodeKind child) => parent switch
    {
        XsmNodeKind.GroupParticle => child is XsmNodeKind.Element or XsmNodeKind.Group or XsmNodeKind.GroupParticle or XsmNodeKind.Any,
        XsmNodeKind.Group => child is XsmNodeKind.GroupParticle or XsmNodeKind.Element,
        XsmNodeKind.AttributeGroup => child is XsmNodeKind.Attribute or XsmNodeKind.AttributeGroup or XsmNodeKind.AnyAttribute,
        XsmNodeKind.Attribute => child == XsmNodeKind.SimpleType,
        XsmNodeKind.Element => true,
        XsmNodeKind.ComplexType => child is not (XsmNodeKind.SimpleType or XsmNodeKind.ComplexType),
        _ => false
    };

    private void AddXsmReferenceFields(ModelDocument doc, XsmItem x)
    {
        IEnumerable<ModelPropertyChoice> Choices(IEnumerable<XsmItem> items, string? current) =>
            new[] { new ModelPropertyChoice(null, "（无）") }.Concat(items.Where(i => i.Id != x.Id && (i.ParentId == null || i.Id == current))
                .Select(i => new ModelPropertyChoice(i.Id, i.DisplayLabel)));
        if (x.Kind is XsmNodeKind.Element or XsmNodeKind.Attribute or XsmNodeKind.Group or XsmNodeKind.AttributeGroup)
        {
            Add("ReferenceName", "引用限定名", x.ReferenceName);
            Add("ReferenceId", "引用本模型声明", x.ReferenceId, choices: Choices(doc.XsmItems.Where(i => i.Kind == x.Kind), x.ReferenceId));
        }
        if (x.Kind is XsmNodeKind.Element or XsmNodeKind.Attribute)
            Add("TypeId", "本模型类型", x.TypeId, choices: Choices(doc.XsmItems.Where(i => i.Kind == XsmNodeKind.SimpleType ||
                x.Kind == XsmNodeKind.Element && i.Kind == XsmNodeKind.ComplexType), x.TypeId));
        if (x.Kind == XsmNodeKind.GroupParticle)
            Add("Compositor", "组合方式", x.Compositor, choices: new[] { "sequence", "choice", "all" }.Select(v => new ModelPropertyChoice(v, v)));
        if (x.Kind == XsmNodeKind.Attribute)
            Add("Use", "使用约束", x.AttributeUse, choices: new[] { new ModelPropertyChoice(null, "（默认）"), new("optional", "可选"), new("required", "必填"), new("prohibited", "禁止") });
    }

    private string? ValidateXsmReferences(ModelDocument doc, XsmItem x)
    {
        if (Fields.Any(f => f.Key == "ReferenceName"))
        {
            string qname = Text("ReferenceName");
            if (qname.Length > 0)
            {
                var parts = qname.Split(':');
                if (parts.Length > 2 || parts.Any(p => p.Length == 0)) return "引用名必须是有效的 XML 限定名。";
                try { foreach (var part in parts) XmlConvert.VerifyNCName(part); }
                catch (XmlException) { return "引用名必须是有效的 XML 限定名。"; }
            }
        }
        return null;
    }

    private void SaveXsmReferences(ModelDocument doc, XsmItem x)
    {
        bool Changed(string key) => Fields.Any(f => f.Key == key && f.IsChanged);
        if (Changed("ReferenceName")) x.ReferenceName = Ref("ReferenceName");
        if (Changed("ReferenceId"))
        {
            x.ReferenceId = Ref("ReferenceId");
            if (doc.XsmItems.FirstOrDefault(i => i.Id == x.ReferenceId) is { } target)
                x.ReferenceName = RenameQName(x.ReferenceName ?? "", target.Name);
        }
        else if (Changed("ReferenceName") && x.ReferenceId != null) x.ReferenceId = null;
        if (Changed("TypeId"))
        {
            x.TypeId = Ref("TypeId");
            if (doc.XsmItems.FirstOrDefault(i => i.Id == x.TypeId) is { } type) x.DataType = RenameQName(x.DataType, type.Name);
        }
        else if (Changed("DataType")) x.TypeId = null;
        if (Changed("Compositor")) x.Compositor = Text("Compositor");
        if (Changed("Use")) x.AttributeUse = Ref("Use");
    }

    private static string RenameQName(string previous, string name)
    {
        var colon = previous.IndexOf(':');
        return colon < 0 ? name : previous[..(colon + 1)] + name;
    }
}
