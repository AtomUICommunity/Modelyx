using System.Xml.Linq;
using Modeling.Domain.Documents;
using Modeling.Domain.XmlSchema;
using Modeling.ModelXml.Export;
using static Modeling.ModelXml.Parsing.XsmNativeFormat;

namespace Modeling.ModelXml.Parsing;

/// <summary>在原始文档中按稳定 ID 更新声明和成员集合，原生派生定义、facet、命名空间等结构始终留在原处。</summary>
internal sealed partial class XsmNativeWriter
{
    private readonly ModelDocument _doc;
    private readonly XDocument _xml;
    private readonly XElement _model;
    private readonly ModelDocument? _before;
    private readonly Dictionary<string, XElement> _objects;
    private readonly HashSet<string> _xmlIds;
    private int _nextId = 1;
    private bool _changed;

    internal XsmNativeWriter(ModelDocument document)
    {
        _doc = document;
        if (!string.IsNullOrWhiteSpace(document.NativeModelXml))
        {
            _xml = XDocument.Parse(document.NativeModelXml, LoadOptions.PreserveWhitespace);
            _model = _xml.Descendants(O + "Model").First(IsDefinition);
            _before = XsmNativeFormat.Read(_model, document.DisplayName).Document;
        }
        else
        {
            _model = new XElement(O + "Model", new XAttribute("Id", "o2"));
            SetIdentity(_model, document.Id);
            _xml = Wrap(_model);
        }
        _objects = _model.DescendantsAndSelf().Where(IsDefinition).GroupBy(Stable).ToDictionary(g => g.Key, g => g.First());
        _xmlIds = _xml.Descendants().Attributes("Id").Select(a => a.Value).ToHashSet(StringComparer.Ordinal);
        _xml.Changed += (_, _) => _changed = true;
    }

    internal string Write()
    {
        if (_before?.DisplayName != _doc.DisplayName) Set(_model, "Name", _doc.DisplayName);
        if (_before == null)
        {
            Set(_model, "Code", _doc.DisplayName);
            AddSchemaLanguage();
        }
        var originals = _before?.XsmItems.ToDictionary(i => i.Id) ?? [];
        var currentIds = _doc.XsmItems.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var item in _doc.XsmItems) Ensure(item.Id, item.Kind.ToString());
        foreach (var item in _doc.XsmItems)
        {
            var e = _objects[item.Id];
            var old = originals.GetValueOrDefault(item.Id);
            if (old?.Kind != item.Kind && e.Name != O + item.Kind.ToString())
            {
                e.Name = O + item.Kind.ToString();
                foreach (var r in _model.Descendants().Where(r => (string?)r.Attribute("Ref") == (string?)e.Attribute("Id"))) r.Name = e.Name;
            }
            if (old == null || old.ParentId != item.ParentId || old.Kind != item.Kind)
            {
                var owner = item.ParentId == null ? _model : _objects.GetValueOrDefault(item.ParentId)
                    ?? throw new InvalidDataException($"XML 对象“{item.DisplayLabel}”的父对象不存在。");
                var container = MemberContainer(owner, item.Kind);
                if (container.AncestorsAndSelf().Contains(e)) throw new InvalidDataException("XML 包含关系形成循环。");
                if (e.Parent != container) { if (e.Parent != null) e.Remove(); container.Add(e); }
            }
            if (old?.Name != item.Name) Set(e, "Name", NullIfEmpty(item.Name));
            if (old?.Code != item.Code || old == null) Set(e, "Code", item.Code ?? (old == null ? NullIfEmpty(item.Name) : null));
            if (old?.Comment != item.Comment) Set(e, "Comment", NullIfEmpty(item.Comment));
            if (old?.DataType != item.DataType && (old != null || item.Kind is XsmNodeKind.Element or XsmNodeKind.Attribute))
                Set(e, "TypeName", NullIfEmpty(item.DataType));
            if (old?.MinOccurs != item.MinOccurs) Set(e, "MinOccurs", item.MinOccurs == "1" ? null : item.MinOccurs);
            if (old?.MaxOccurs != item.MaxOccurs) Set(e, "MaxOccurs", item.MaxOccurs == "1" ? null : item.MaxOccurs);
            if (old?.ReferenceName != item.ReferenceName) Set(e, "ReferenceName", item.ReferenceName);
            if (old?.ReferenceId != item.ReferenceId) Reference(e, "Reference", item.ReferenceId);
            if (old?.TypeId != item.TypeId) Reference(e, item.Kind + ".Type", item.TypeId);
            if (item.Kind == XsmNodeKind.GroupParticle && old?.Compositor != item.Compositor)
                Set(e, "GroupParticle.GroupType", item.Compositor == "sequence" ? null : item.Compositor);
            if (item.Kind == XsmNodeKind.Attribute && old?.AttributeUse != item.AttributeUse) Set(e, "Use", item.AttributeUse);
        }

        WriteDiagrams();
        foreach (var id in originals.Keys.Where(id => !currentIds.Contains(id))) Remove(id);
        if (_before != null && !_changed) return _doc.NativeModelXml!;
        return (_xml.Declaration == null ? "" : _xml.Declaration + Environment.NewLine) + _xml.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>返回原生拥有集合；旧工作台的元素直接子项通过隐式的 sequence 写成合法的 层次。</summary>
    private XElement MemberContainer(XElement owner, XsmNodeKind kind)
    {
        string parent = owner.Name.LocalName;
        if (parent == "Model") return Collection(owner, "Model.Items");
        if (parent == "GroupParticle") return Collection(owner, "GroupParticle.Items");
        if (parent == "AttributeGroup") return Collection(owner, kind == XsmNodeKind.AnyAttribute ? "AnyAttribute" : "Attributes");
        if (parent is "ComplexType" or "Element" or "Group")
        {
            if (kind is XsmNodeKind.Attribute or XsmNodeKind.AttributeGroup) return Collection(owner, parent + ".Attributes");
            if (kind == XsmNodeKind.AnyAttribute) return Collection(owner, parent + ".AnyAttribute");
            if (kind is XsmNodeKind.ComplexType or XsmNodeKind.SimpleType) return Collection(owner, parent + ".EmbeddedType");
            var group = Collection(owner, parent switch { "ComplexType" => "ComplexType.Group", "Group" => "GroupParticle", _ => "Group" });
            if (kind is XsmNodeKind.GroupParticle or XsmNodeKind.Group) return group;
            var particle = group.Element(O + "GroupParticle");
            if (particle == null)
            {
                particle = Ensure(Guid.NewGuid().ToString("N"), "GroupParticle");
                Set(particle, "AtomPD.ImplicitGroup", "1");
                group.Add(particle);
            }
            return Collection(particle, "GroupParticle.Items");
        }
        if (parent == "Attribute" && kind == XsmNodeKind.SimpleType) return Collection(owner, "EmbeddedType");
        throw new InvalidDataException($"XML {parent} 不能包含 {kind}。");
    }

    /// <summary>新建文件指向 随附的 XML Schema Definition 1.0 资源和 xs 命名空间。</summary>
    private void AddSchemaLanguage()
    {
        const string lang = "XML Schema Definition 1.0", code = "XML Schema Definition";
        const string target = "35C78E17-809A-4234-A469-846E88A581E9", targetClass = "40249E0F-D7DA-41DC-8056-6199DCA3A7D8";
        var shortcut = Ensure(_doc.Id + "/schema-language", "Shortcut");
        Set(shortcut, "Name", lang); Set(shortcut, "Code", code);
        Set(shortcut, "TargetID", target); Set(shortcut, "TargetClassID", targetClass); Set(shortcut, "GenerationType", "0");
        Collection(_model, "SchemaLanguage").Add(shortcut);
        var external = Ensure(_doc.Id + "/schema-target", "TargetModel");
        Set(external, "Name", lang); Set(external, "Code", code);
        Set(external, "TargetModelURL", "file:///%[XSL]%/xsd.xsl");
        Set(external, "TargetModelID", target); Set(external, "TargetModelClassID", targetClass);
        Reference(external, "SessionShortcuts", Stable(shortcut));
        Collection(_model, "TargetModels").Add(external);
        var ns = Ensure(_doc.Id + "/namespace/xs", "XmlNamespace");
        Set(ns, "Prefix", "xs"); Set(ns, "Uri", "http://www.w3.org/2001/XMLSchema");
        Collection(_model, "XmlNamespaces").Add(ns);
        Set(_model, "Namespaces", "http://www.w3.org/2001/XMLSchema\txs");
    }

    private XElement Ensure(string id, string type)
    {
        if (_objects.TryGetValue(id, out var e)) return e;
        string xmlId;
        do xmlId = "o" + ++_nextId; while (!_xmlIds.Add(xmlId));
        e = new XElement(O + type, new XAttribute("Id", xmlId));
        SetIdentity(e, id);
        _objects.Add(id, e);
        return e;
    }

    private static void SetIdentity(XElement e, string id)
    {
        var guid = PdmXmlExporter.FormatObjectId(id);
        Set(e, "ObjectID", guid);
        if (guid != id) Set(e, "AtomPD.Id", id);
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
    private static void Set(XElement e, string key, string? value)
    {
        if (Value(e, key) != value) e.SetElementValue(A + key, value);
    }
    private static XElement Collection(XElement e, string key)
    {
        if (e.Element(C + key) is { } existing) return existing;
        var collection = new XElement(C + key); e.Add(collection); return collection;
    }
    private void Reference(XElement owner, string field, string? id)
    {
        var old = owner.Element(C + field);
        if (id == null) { old?.Remove(); return; }
        if (!_objects.TryGetValue(id, out var target)) throw new InvalidDataException($"XML {field} 引用的对象 {id} 不存在。");
        if (old?.Elements().FirstOrDefault()?.Attribute("Ref")?.Value == target.Attribute("Id")!.Value) return;
        Collection(owner, field).ReplaceNodes(new XElement(target.Name, new XAttribute("Ref", target.Attribute("Id")!.Value)));
    }
    private void Remove(string id)
    {
        if (!_objects.TryGetValue(id, out var e)) return;
        string xmlId = e.Attribute("Id")!.Value;
        _model.Descendants().Where(r => (string?)r.Attribute("Ref") == xmlId).Remove();
        if (e.Parent != null) e.Remove();
    }
}
