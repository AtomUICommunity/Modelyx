using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;
using Modeling.Domain.XmlSchema;

namespace Modeling.ModelXml.Parsing;

/// <summary>读取 XML Schema 模型的对象、引用、声明层次和真实图纸。</summary>
public static partial class XsmNativeFormat
{
    internal static readonly XNamespace O = PdmXmlNamespaces.ObjectNs, C = PdmXmlNamespaces.CollectionNs, A = PdmXmlNamespaces.AttributeNs;
    internal static string? Value(XElement e, string name) => e.Element(A + name)?.Value;
    internal static string Stable(XElement e) => Value(e, "AtomPD.Id") ?? Value(e, "ObjectID") ?? (string)e.Attribute("Id")!;
    internal static bool IsDefinition(XElement e) => e.Name.Namespace == O && e.Attribute("Id") != null;
    private static readonly IReadOnlyDictionary<string, XsmNodeKind> Types =
        Enum.GetValues<XsmNodeKind>().ToDictionary(k => k.ToString(), StringComparer.Ordinal);
    private static bool IsItem(XElement e) => IsDefinition(e) && Types.ContainsKey(e.Name.LocalName) && Value(e, "AtomPD.ImplicitGroup") != "1";

    /// <summary>按 XML 的 Id 解开前向引用。源文件 ObjectID 和图符局部 Id 不相互混用。</summary>
    public static PdmImportResult Read(XElement model, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(model);
        var source = model.Document == null ? Wrap(new XElement(model)) : model.Document;
        var doc = new ModelDocument
        {
            Id = Stable(model), Kind = ModelKind.XmlSchema, DisplayName = Value(model, "Name") ?? Path.GetFileNameWithoutExtension(sourceName),
            NativeModelXml = source.Declaration == null ? source.ToString(SaveOptions.DisableFormatting)
                : source.Declaration + Environment.NewLine + source.ToString(SaveOptions.DisableFormatting)
        };
        var result = new PdmImportResult { Document = doc };
        var definitions = model.DescendantsAndSelf().Where(IsDefinition).ToDictionary(e => (string)e.Attribute("Id")!, StringComparer.Ordinal);
        var itemDefinitions = definitions.Values.Where(IsItem).ToArray();
        foreach (var e in itemDefinitions)
        {
            string? Pointer(string key) => Resolve(e.Element(C + key)?.Elements().FirstOrDefault(), definitions) is { } member ? Stable(member) : null;
            var item = new XsmItem
            {
                Id = Stable(e), Kind = Types[e.Name.LocalName], Name = Value(e, "Name") ?? "", Code = Value(e, "Code"),
                Comment = Value(e, "Comment") ?? "", DataType = Value(e, "TypeName") ?? "",
                ReferenceName = Value(e, "ReferenceName"), ReferenceId = Pointer("Reference"), TypeId = Pointer(e.Name.LocalName + ".Type"),
                MinOccurs = Value(e, "MinOccurs") ?? "1", MaxOccurs = Value(e, "MaxOccurs") ?? "1",
                Compositor = Value(e, "GroupParticle.GroupType") ?? "sequence", AttributeUse = Value(e, "Use"),
                ParentId = e.Ancestors().FirstOrDefault(IsItem) is { } parent ? Stable(parent) : null
            };
            doc.XsmItems.Add(item);
        }

        var byId = doc.XsmItems.ToDictionary(i => i.Id);
        foreach (var e in definitions.Values.Where(e => e.Name == O + "XMLDiagram"))
            doc.Diagrams.Add(ReadDiagram(e, definitions, byId, result, sourceName));
        if (Resolve(model.Element(C + "DefaultDiagram")?.Elements().FirstOrDefault(), definitions) is { } preferred)
            doc.DefaultDiagramId = Stable(preferred);
        result.ImportedDiagramCount = doc.Diagrams.Count;
        result.ImportedSymbolCount = doc.Diagrams.Sum(d => d.TotalNodeCount + d.EdgeSymbols.Count + d.NoteLinks.Count);
        var preserved = definitions.Values.Where(e => !IsItem(e) && e.Name.LocalName is not ("Model" or "XMLDiagram" or "Shortcut" or "TargetModel")
            && !e.Name.LocalName.EndsWith("Symbol", StringComparison.Ordinal) && Value(e, "AtomPD.ImplicitGroup") != "1")
            .GroupBy(e => e.Name.LocalName).OrderBy(g => g.Key).Select(g => $"{g.Key} × {g.Count()}").ToArray();
        if (preserved.Length != 0)
            result.Diagnostics.Add(new ModelDiagnostic("XSM201", DiagnosticSeverity.Info,
                "以下 XML 构造随模型保存，暂未提供独立属性页：" + string.Join("、", preserved), location: sourceName));
        return result;
    }

    private static XElement? Resolve(XElement? pointer, Dictionary<string, XElement> definitions) =>
        PdmXmlNamespaces.GetReferenceId(pointer) is { } id ? definitions.GetValueOrDefault(id) : null;

    /// <summary>叠加已建模字段的更改，保留来自源文件的扩展、约束、标注、纸张设置及其它未改内容。</summary>
    public static string Write(ModelDocument document) => new XsmNativeWriter(document).Write();

    internal static XDocument Wrap(XElement model) => new(new XDeclaration("1.0", "utf-8", null),
        new XProcessingInstruction("PowerDesigner", "signature=\"XSM_MODEL\" Type=\"{029EAF0C-06EE-4282-8CB2-D70732085DEF}\" Target=\"XML Schema Definition 1.0\" version=\"16.6.6.5643\""),
        new XElement("Model", new XAttribute(XNamespace.Xmlns + "a", A), new XAttribute(XNamespace.Xmlns + "c", C), new XAttribute(XNamespace.Xmlns + "o", O),
            new XElement(O + "RootObject", new XAttribute("Id", "o1"), new XElement(C + "Children", model))));
}
