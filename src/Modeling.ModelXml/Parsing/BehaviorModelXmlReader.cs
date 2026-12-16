using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>解析业务流程和 UML 类模型，包括包内、嵌套流程内以及图形内联定义的对象。</summary>
internal sealed partial class BehaviorModelXmlReader
{
    private static readonly XNamespace O = PdmXmlNamespaces.ObjectNs;
    private static readonly XNamespace C = PdmXmlNamespaces.CollectionNs;
    private readonly XElement _model;
    private readonly string _source;
    private readonly ModelDocument _doc;
    private readonly PdmImportResult _result = new();
    private readonly Dictionary<string, XElement> _definitions;
    private readonly Dictionary<string, (string Id, DiagramSymbolKind Kind)> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Id, string From, string To, string Style, string Label, string SourceCard, string TargetCard)> _relations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _lanes = new(StringComparer.Ordinal);
    private readonly bool _legacyExport;
    private readonly bool _bpm;

    /// <summary>初始化按 XML 局部标识索引的读取器，保持 ObjectID。</summary>
    public BehaviorModelXmlReader(XElement model, string source, ModelKind kind)
    {
        _model = model;
        _source = source;
        _bpm = kind == ModelKind.BusinessProcess;
        _doc = new ModelDocument { Kind = kind, DisplayName = A(model, "Name") ?? Path.GetFileNameWithoutExtension(source), Id = Stable(model) };
        _definitions = model.Descendants().Where(e => e.Name.Namespace == O && e.Attribute("Id") != null)
            .ToDictionary(XmlId, StringComparer.Ordinal);
        // 早期 AtomPD 导出使用 Object1 为起点，没有源文件处理指令，也没有图纸。
        _legacyExport = model.Document?.Nodes().OfType<XProcessingInstruction>().Any(p => p.Target.Equals("PowerDesigner", StringComparison.OrdinalIgnoreCase)) != true
            && A(model, "Code") == (_bpm ? "BPM" : "OOM");
    }

    /// <summary>先读取真实对象，再解析关系与图纸，报告当前领域模型无法承载的图形类型。</summary>
    public PdmImportResult Read()
    {
        if (_bpm) ReadBpm(); else ReadOom();
        ReadDiagrams();
        _result.Document = _doc;
        _result.ImportedDiagramCount = _doc.Diagrams.Count;
        _result.ImportedSymbolCount = _doc.Diagrams.Sum(d => d.NodeSymbols.Count + d.EdgeSymbols.Count + d.Annotations.Count + d.NoteLinks.Count);
        return _result;
    }

    private static string XmlId(XElement e) => e.Attribute("Id")!.Value;
    private static string Stable(XElement e) => A(e, "AtomPD.Id") ?? A(e, "ObjectID") ?? e.Attribute("Id")?.Value ?? Guid.NewGuid().ToString("N");
    private static string? A(XElement e, string key) => PdmXmlNamespaces.GetAttributeText(e, key);
    private static bool Flag(XElement e, string key) => A(e, key) is "1" or "-1" or "true" or "True";
    private static string Name(XElement e) => A(e, "Name") ?? A(e, "Code") ?? XmlId(e);
    private static string? Ref(XElement e, string key) =>
        PdmXmlNamespaces.GetReferenceId(e.Element(C + key)?.Elements().FirstOrDefault(o => o.Name.Namespace == O));
    private static IEnumerable<XElement> Owned(XElement e, string collection, string type) =>
        e.Element(C + collection)?.Elements(O + type).Where(x => x.Attribute("Id") != null) ?? [];
    private IEnumerable<XElement> Of(params string[] types) => _definitions.Values.Where(e => types.Contains(e.Name.LocalName, StringComparer.Ordinal));
    private string? RefType(XElement e, string key) => Ref(e, key) is { } id && _definitions.TryGetValue(id, out var type)
        ? A(type, "Code") ?? Name(type) : null;
    private void Warn(string code, string message, XElement e) => _result.Diagnostics.Add(new ModelDiagnostic(code,
        DiagnosticSeverity.Warning, message, location: PdmXmlNamespaces.FormatLineLocation(e, _source)));

    private (string? From, string? To) Ends(XElement e) => _legacyExport
        ? (Ref(e, "Object1"), Ref(e, "Object2")) : (Ref(e, "Object2"), Ref(e, "Object1"));

    private bool NodesExist(string? from, string? to, XElement relation)
    {
        if (from != null && to != null && _nodes.ContainsKey(from) && _nodes.ContainsKey(to)) return true;
        Warn(_bpm ? "BPM202" : "OOM202", $"关系“{Name(relation)}”的端点无法映射，已跳过（{from} → {to}）。", relation);
        return false;
    }

    private void ReadOom()
    {
        ReadObjectPackages();
        foreach (var e in Of("Class", "Interface", "Enumeration", "Actor", "UseCase", "UMLObject", "Activity", "State", "Start", "End", "Decision", "Synchronization", "Component", "Node", "ComponentInstance"))
        {
            var stereotype = A(e, "Stereotype");
            OomClassifierKind kind = e.Name.LocalName switch
            {
                "Interface" => OomClassifierKind.Interface, "Enumeration" => OomClassifierKind.Enum,
                "Actor" => OomClassifierKind.Actor, "UseCase" => OomClassifierKind.UseCase,
                "UMLObject" => OomClassifierKind.Lifeline,
                "Activity" or "Decision" or "Synchronization" => OomClassifierKind.ActivityAction,
                "State" => OomClassifierKind.State,
                "Start" => OomClassifierKind.InitialState,
                "End" => OomClassifierKind.FinalState,
                "Component" or "ComponentInstance" => OomClassifierKind.Component,
                "Node" => OomClassifierKind.DeploymentNode,
                _ when Flag(e, "Class.Abstract") || Flag(e, "Abstract") => OomClassifierKind.AbstractClass,
                _ when Enum.TryParse<OomClassifierKind>(stereotype, true, out var k) => k,
                _ when stereotype?.Equals("enumeration", StringComparison.OrdinalIgnoreCase) == true => OomClassifierKind.Enum,
                _ => OomClassifierKind.Class
            };
            string displayName = A(e, "Name") ?? (kind == OomClassifierKind.Lifeline ? RefType(e, "InstantiationClass") : null) ?? Name(e);
            var cls = new OomClassifier { Id = Stable(e), Name = A(e, "Code") ?? displayName, DisplayName = displayName, Kind = kind,
                PackageId = PackageOf(e), NumberId = A(e, "NumberID"), PreCondition = e.Element(PdmXmlNamespaces.AttributeNs + "PreCondition")?.Value,
                PostCondition = e.Element(PdmXmlNamespaces.AttributeNs + "PostCondition")?.Value,
                Namespace = A(e, "Namespace") ?? string.Join(".", e.Ancestors(O + "Package").Reverse().Select(p => A(p, "Code") ?? Name(p))),
                SourceObjectId = A(e, "AtomPD.SourceObjectId") ?? A(e, "ObjectID"), Comment = A(e, "Comment") ?? "" };
            foreach (var a in Owned(e, "Attributes", "Attribute").Concat(Owned(e, "Literals", "EnumerationLiteral")))
                cls.Attributes.Add(new OomAttribute { Id = Stable(a), Name = A(a, "Code") ?? Name(a), DataType = A(a, "DataType") ?? RefType(a, "ObjectDataType") ?? "string",
                    Visibility = Visibility(a, "Attribute"), IsStatic = Flag(a, "Attribute.Static"), DefaultValue = A(a, "InitialValue") ?? A(a, "Attribute.InitialValue"),
                    Comment = A(a, "Comment") ?? "" });
            foreach (var op in Owned(e, "Operations", "Operation"))
                cls.Operations.Add(new OomOperation { Id = Stable(op), Name = A(op, "Code") ?? Name(op),
                    ReturnType = A(op, "ReturnType") ?? RefType(op, "ObjectReturnType") ?? "void",
                    ParametersSignature = A(op, "ParametersSignature") ?? string.Join(", ", Owned(op, "Parameters", "Parameter").Select(Parameter)),
                    Visibility = Visibility(op, "Operation"), IsStatic = Flag(op, "Operation.Static"), IsAbstract = Flag(op, "Operation.Abstract"),
                    Comment = A(op, "Comment") ?? "" });
            _doc.OomClassifiers.Add(cls);
            _nodes.Add(XmlId(e), (cls.Id, kind switch
            {
                OomClassifierKind.Actor => DiagramSymbolKind.UmlActor,
                OomClassifierKind.UseCase => DiagramSymbolKind.UmlUseCase,
                OomClassifierKind.Lifeline => DiagramSymbolKind.UmlLifeline,
                OomClassifierKind.ActivityAction => DiagramSymbolKind.UmlActivityAction,
                OomClassifierKind.State => DiagramSymbolKind.UmlState,
                OomClassifierKind.InitialState => DiagramSymbolKind.UmlInitialState,
                OomClassifierKind.FinalState => DiagramSymbolKind.UmlFinalState,
                OomClassifierKind.Component => DiagramSymbolKind.UmlComponent,
                OomClassifierKind.DeploymentNode => DiagramSymbolKind.UmlNode,
                _ => DiagramSymbolKind.UmlClassifier
            }));
        }
        foreach (var e in Of("Association", "Generalization", "Realization", "Dependency", "UseCaseAssociation", "Message", "Transition", "ActivityFlow", "NodeAssociation"))
        {
            var (from, to) = Ends(e);
            if (!NodesExist(from, to, e)) continue;
            OomRelationKind kind = e.Name.LocalName switch
            {
                "Generalization" => OomRelationKind.Inheritance, "Realization" => OomRelationKind.Realization, "Dependency" => DependencyKind(e),
                "UseCaseAssociation" => OomRelationKind.UseCaseAssociation, "Message" => OomRelationKind.Message,
                "Transition" => OomRelationKind.Transition, "ActivityFlow" => OomRelationKind.ActivityFlow,
                "NodeAssociation" => OomRelationKind.NodeLink,
                _ when A(e, "RoleAIndicator") == "C" || A(e, "RoleBIndicator") == "C" => OomRelationKind.Composition,
                _ when A(e, "RoleAIndicator") == "A" || A(e, "RoleBIndicator") == "A" => OomRelationKind.Aggregation,
                _ when Enum.TryParse<OomRelationKind>(A(e, "Stereotype"), true, out var k) => k,
                _ => OomRelationKind.Association
            };
            var rel = new OomRelationship { Id = Stable(e), Name = A(e, "Name") ?? "", Kind = kind, SourceClassifierId = _nodes[from!].Id,
                PackageId = PackageOf(e), Code = A(e, "Code"),
                TargetClassifierId = _nodes[to!].Id, SourceMultiplicity = A(e, "RoleBMultiplicity") ?? "", TargetMultiplicity = A(e, "RoleAMultiplicity") ?? "" };
            _doc.OomRelationships.Add(rel);
            string label = kind switch { OomRelationKind.Include => "«include»", OomRelationKind.Extend => "«extend»", _ => rel.Name };
            _relations.Add(XmlId(e), (rel.Id, from!, to!, "Uml" + kind, label, rel.SourceMultiplicity, rel.TargetMultiplicity));
        }
    }

    private string Parameter(XElement p)
    {
        string type = A(p, "Parameter.DataType") ?? A(p, "DataType") ?? RefType(p, "ObjectDataType") ?? "object";
        if (Flag(p, "Parameter.Array")) type += "[]";
        string modifier = A(p, "ParameterType") switch { "O" => "out ", "IO" => "ref ", _ => "" };
        return $"{modifier}{type} {A(p, "Code") ?? Name(p)}";
    }

    private static OomVisibility Visibility(XElement e, string prefix) =>
        (A(e, prefix + ".Visibility") ?? A(e, "Visibility")) switch
        {
            "#" or "Protected" => OomVisibility.Protected, "-" or "Private" => OomVisibility.Private,
            "~" or "*" or "Internal" => OomVisibility.Internal, _ => OomVisibility.Public
        };
}
