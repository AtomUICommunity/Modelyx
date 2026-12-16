using System.Xml.Linq;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Documents;
using Modeling.Domain.ObjectOriented;
using Modeling.ModelXml.Parsing;

namespace Modeling.ModelXml.Export;

/// <summary>写出流程图和 UML 类图的 对象、属性和带类型的引用。</summary>
internal sealed partial class BehaviorModelXmlWriter
{
    private static readonly XNamespace A = PdmXmlNamespaces.AttributeNs;
    private static readonly XNamespace C = PdmXmlNamespaces.CollectionNs;
    private static readonly XNamespace O = PdmXmlNamespaces.ObjectNs;
    private readonly ModelDocument _document;
    private readonly bool _bpm;
    private readonly XElement _model;
    private readonly Dictionary<string, XElement> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _relations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _lanes = new(StringComparer.Ordinal);
    private int _sequence = 2;

    /// <summary>构造单次导出的 XML 标识表，每个定义仅写入一次，所有引用共用它的局部 Id。</summary>
    public BehaviorModelXmlWriter(ModelDocument document, bool bpm)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _bpm = bpm;
        _model = Definition("Model", document.Id, document.DisplayName, bpm ? "BPM" : "OOM");
    }

    /// <summary>封装带源文件模型类别 GUID、签名与文件版本的 XML 文件。</summary>
    public string Write()
    {
        if (_bpm) WriteBusinessProcess(); else WriteObjectModel();
        WriteDiagrams();
        var root = new XElement("Model", new XAttribute(XNamespace.Xmlns + "a", A), new XAttribute(XNamespace.Xmlns + "c", C),
            new XAttribute(XNamespace.Xmlns + "o", O), new XElement(O + "RootObject", new XAttribute("Id", "o1"),
                Attr("SessionID", Guid.Empty.ToString("D")), new XElement(C + "Children", _model)));
        var header = new XProcessingInstruction("PowerDesigner", string.Join(" ", new XAttribute("AppLocale", "UTF16"),
            new XAttribute("ID", "{" + PdmXmlExporter.FormatObjectId(_document.Id) + "}"), new XAttribute("Name", _document.DisplayName),
            new XAttribute("Type", _bpm ? "{3D3C409C-B60D-430E-A1C4-B880653AC634}" : "{18112060-1A4B-11D1-83D9-444553540000}"),
            new XAttribute("signature", _bpm ? "BPM_MODEL_XML" : "CLD_OBJECT_MODEL"), new XAttribute("version", "16.6.6.5643")));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + new XDocument(header, root);
    }

    /// <summary>建立源文件可读的 GUID，并保留旧工程中非源文件形式的工作台稳定标识。</summary>
    private XElement Definition(string tag, string id, string? name = null, string? code = null)
    {
        string guid = PdmXmlExporter.FormatObjectId(id);
        return new XElement(O + tag, new XAttribute("Id", $"o{_sequence++}"), Attr("ObjectID", guid),
            id == guid ? null : Attr("AtomPD.Id", id), Attr("Name", name), Attr("Code", code));
    }

    private static XElement? Attr(string key, string? value) => value == null ? null : new XElement(A + key, value);

    private static XElement Ref(string collection, XElement target) =>
        new(C + collection, new XElement(target.Name, new XAttribute("Ref", target.Attribute("Id")!.Value)));

    /// <summary>把同种对象聚合到所属集合，保留输入的对象顺序。</summary>
    private static void Append(XElement owner, string collection, XElement item)
    {
        var group = owner.Element(C + collection);
        if (group == null) { group = new XElement(C + collection); owner.Add(group); }
        group.Add(item);
    }

    /// <summary>序列化分类器、可见性、属性默认值、操作签名以及有方向和多重性的 UML 关系。</summary>
    private void WriteObjectModel()
    {
        WriteObjectPackages();
        foreach (var cls in _document.OomClassifiers)
        {
            string tag = cls.Kind switch
            {
                OomClassifierKind.Interface => "Interface",
                OomClassifierKind.Actor => "Actor",
                OomClassifierKind.UseCase => "UseCase",
                OomClassifierKind.Lifeline => "UMLObject",
                OomClassifierKind.ActivityAction => "Activity",
                OomClassifierKind.State => "State",
                OomClassifierKind.InitialState => "Start",
                OomClassifierKind.FinalState => "End",
                OomClassifierKind.Component => "Component",
                OomClassifierKind.DeploymentNode => "Node",
                _ => "Class"
            };
            var e = Definition(tag, cls.Id, cls.DisplayName, cls.Name);
            e.Add(Attr("NumberID", cls.NumberId), Attr("PreCondition", cls.PreCondition), Attr("PostCondition", cls.PostCondition));
            e.Add(Attr("Namespace", cls.Namespace), Attr("Comment", cls.Comment), Attr("AtomPD.SourceObjectId", cls.SourceObjectId));
            if (cls.Kind == OomClassifierKind.AbstractClass) e.Add(Attr("Class.Abstract", "1"));
            if (cls.Kind == OomClassifierKind.Enum) e.Add(Attr("Stereotype", "enumeration"));
            foreach (var member in cls.Attributes)
            {
                var m = Definition("Attribute", member.Id, member.Name, member.Name);
                m.Add(Attr("DataType", member.DataType), Attr("Attribute.Visibility", Visibility(member.Visibility)),
                    Attr("Attribute.Static", member.IsStatic ? "1" : null), Attr("InitialValue", member.DefaultValue), Attr("Comment", member.Comment));
                Append(e, "Attributes", m);
            }
            foreach (var op in cls.Operations)
            {
                var m = Definition("Operation", op.Id, op.Name, op.Name);
                m.Add(Attr("ReturnType", op.ReturnType), Attr("Operation.Visibility", Visibility(op.Visibility)),
                    Attr("Operation.Static", op.IsStatic ? "1" : null), Attr("Operation.Abstract", op.IsAbstract ? "1" : null),
                    Attr("ParametersSignature", op.ParametersSignature), Attr("Comment", op.Comment));
                WriteParameters(m, op);
                Append(e, "Operations", m);
            }
            _nodes.Add(cls.Id, e);
            string collection = tag switch
            {
                "Class" => "Classes",
                "UMLObject" => "Model.Objects",
                "Activity" => "Activities",
                _ => tag + "s"
            };
            Append(PackageOwner(cls.PackageId), collection, e);
        }
        foreach (var relation in _document.OomRelationships)
        {
            if (!_nodes.TryGetValue(relation.SourceClassifierId, out var source) || !_nodes.TryGetValue(relation.TargetClassifierId, out var target)) continue;
            string tag = relation.Kind switch
            {
                OomRelationKind.Inheritance => "Generalization",
                OomRelationKind.Realization => "Realization",
                OomRelationKind.Dependency or OomRelationKind.Include or OomRelationKind.Extend => "Dependency",
                OomRelationKind.UseCaseAssociation => "UseCaseAssociation",
                OomRelationKind.Message => "Message",
                OomRelationKind.Transition => "Transition",
                OomRelationKind.ActivityFlow => "ActivityFlow",
                OomRelationKind.NodeLink => "NodeAssociation",
                _ => "Association"
            };
            var e = Definition(tag, relation.Id, relation.Name, relation.Code ?? relation.Name);
            e.Add(Attr("Stereotype", relation.Kind switch { OomRelationKind.Include => "include", OomRelationKind.Extend => "extend", _ => null }));
            e.Add(Attr("RoleBMultiplicity", relation.SourceMultiplicity), Attr("RoleAMultiplicity", relation.TargetMultiplicity),
                Attr("RoleBIndicator", relation.Kind switch { OomRelationKind.Aggregation => "A", OomRelationKind.Composition => "C", _ => null }),
                Ref("Object1", target), Ref("Object2", source));
            _relations.Add(relation.Id, e);
            Append(PackageOwner(relation.PackageId), tag == "Dependency" ? "Dependencies" : tag + "s", e);
        }
    }

    private static string Visibility(OomVisibility value) => value switch
    {
        OomVisibility.Private => "-", OomVisibility.Protected => "#", OomVisibility.Internal => "*", _ => "+"
    };

    /// <summary>把操作的类型及参数名拆为源文件 Parameter 对象，泛型内的逗号不分隔参数；完整签名也随操作保留。</summary>
    private void WriteParameters(XElement operation, OomOperation op)
    {
        string signature = op.ParametersSignature;
        int start = 0, depth = 0, index = 0;
        for (int i = 0; i <= signature.Length; i++)
        {
            char ch = i == signature.Length ? ',' : signature[i];
            if (ch is '(' or '[' or '<') depth++;
            if (ch is ')' or ']' or '>') depth--;
            if (ch != ',' || depth != 0) continue;
            string parameter = signature[start..i].Trim();
            start = i + 1;
            int split = parameter.LastIndexOf(' ');
            if (split <= 0) continue;
            string type = parameter[..split].Trim();
            string name = parameter[(split + 1)..];
            string mode = type.StartsWith("out ", StringComparison.Ordinal) ? "O" : type.StartsWith("ref ", StringComparison.Ordinal) ? "IO" : "I";
            if (mode != "I") type = type[4..].Trim();
            var e = Definition("Parameter", op.Id + "/parameter/" + index++, name, name);
            e.Add(Attr("Parameter.DataType", type), Attr("ParameterType", mode));
            Append(operation, "Parameters", e);
        }
    }
}
