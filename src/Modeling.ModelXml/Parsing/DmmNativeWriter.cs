using System.Xml.Linq;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.ModelXml.Export;
using static Modeling.ModelXml.Parsing.DmmNativeFormat;

namespace Modeling.ModelXml.Parsing;

/// <summary>在原始 ILM 模型内同步受支持对象和图纸，保留复制服务定义、外部快捷方式、脚本和扩展配置。</summary>
internal sealed partial class DmmNativeWriter
{
    private readonly ModelDocument _doc;
    private readonly ModelDocument? _before;
    private readonly XDocument _xml;
    private readonly XElement _model;
    private readonly Dictionary<string,XElement> _objects;
    private readonly HashSet<string> _xmlIds;
    private int _nextId;
    private bool _changed;

    /// <summary>保留原 XML 命名空间和局部 ID，以便未知组件的引用在编辑后仍有效。</summary>
    internal DmmNativeWriter(ModelDocument doc)
    {
        _doc = doc;
        if (!string.IsNullOrWhiteSpace(doc.NativeModelXml))
        {
            _xml = XDocument.Parse(doc.NativeModelXml, LoadOptions.PreserveWhitespace);
            _model = _xml.Descendants(O+"Model").First(Defined);
            _before = Read(_model, doc.DisplayName).Document;
        }
        else
        {
            _model = new XElement(O+"Model", new XAttribute("Id","o2"));
            Identity(_model,doc.Id);
            _xml = Wrap(_model);
        }
        _objects = _model.DescendantsAndSelf().Where(Defined).GroupBy(Stable).ToDictionary(g => g.Key,g => g.First());
        _xmlIds = _xml.Descendants().Attributes("Id").Select(a => a.Value).ToHashSet();
        _xml.Changed += (_,_) => _changed = true;
    }

    /// <summary>先分配各图各对象的本地标识，再同步对象和关系，最后仅清理已知且被用户删除的项目。</summary>
    internal string Write()
    {
        Set(_model,"Name",_doc.DisplayName);
        if (_before == null) Set(_model,"Code",_doc.DisplayName);
        var diagrams = _doc.Diagrams.Where(d => d.Kind == DiagramKind.DataMovement).ToList();
        var originalNodes = _before?.DmmNodes.ToDictionary(n => n.Id) ?? [];
        var originalFlows = _before?.DmmFlows.ToDictionary(f => f.Id) ?? [];
        foreach (var n in _doc.DmmNodes)
        {
            var diagram = diagrams.FirstOrDefault(d => d.NodeSymbols.Any(s => s.ModelObjectId == n.Id));
            string type = n.NativeType ?? NewType(n.NodeKind, diagram?.NativeDiagramType);
            if (!NodeCollections.ContainsKey(type)) throw new InvalidDataException($"不支持新建 DMM 对象类型 {type}。");
            Ensure(n.Id,type);
            foreach (var column in n.Columns) Ensure(column.Id,"DataStructureColumn");
        }
        foreach (var n in _doc.DmmNodes)
        {
            var element = _objects[n.Id];
            var original = originalNodes.GetValueOrDefault(n.Id);
            var diagram = diagrams.FirstOrDefault(d => d.NodeSymbols.Any(s => s.ModelObjectId == n.Id));
            string? owner = n.ParentId ?? (original == null ? diagram?.PackageId : null);
            Place(element, Parent(owner), NodeCollections[element.Name.LocalName], original == null || original.ParentId != owner);
            Set(element,"Name",n.Name); Set(element,"Code",n.Code);
            if (n.NativeType == null || Value(element,"AtomPD.NodeKind") != null) Set(element,"AtomPD.NodeKind",n.NodeKind);
            Set(element,RuleField(element.Name.LocalName),n.TransformationRule);
            WriteColumns(element,n,original);
        }
        foreach (var f in _doc.DmmFlows)
        {
            var original = originalFlows.GetValueOrDefault(f.Id);
            var diagram = diagrams.FirstOrDefault(d => d.EdgeSymbols.Any(s => s.ModelRelationId == f.Id));
            string type = f.NativeType ?? (diagram?.NativeDiagramType switch { "TransformationDiagram" => "DataFlow",
                "TransformationControlFlowDiagram" => "ControlFlow", _ => "DataConnection" });
            var element = Ensure(f.Id, type);
            string? owner = f.ParentId ?? (original == null ? diagram?.PackageId : null);
            Place(element,Parent(owner),type+"s",original == null || original.ParentId != owner);
            Set(element,"Name",f.Label); Set(element,"Code",f.Code);
            string? access = f.AccessType;
            if (type == "DataConnection" && original == null && access == null)
                access = _doc.DmmNodes.FirstOrDefault(n => n.Id == f.TargetNodeId)?.NodeKind == "Target" ? "WO" : "RO";
            Set(element,"DataConnection.AccessType",access);
            // 源文件模型对象允许与图符采用不同方向；对新建的写库连接按 WO 保存合法数据库端并记下工作台的连线方向。
            bool reverse = type == "DataConnection" && original == null && access == "WO" &&
                _objects[f.SourceNodeId].Name == O+"TransformationProcess" && _objects[f.TargetNodeId].Name == O+"Database";
            if (reverse) Set(element,"AtomPD.ReverseEndpoints","1");
            bool swapped = Value(element,"AtomPD.ReverseEndpoints") == "1";
            Reference(element,"Object2",swapped ? f.TargetNodeId : f.SourceNodeId);
            Reference(element,"Object1",swapped ? f.SourceNodeId : f.TargetNodeId);
        }
        WriteDiagrams(diagrams);
        RemoveMissing(originalFlows.Keys,_doc.DmmFlows.Select(f => f.Id));
        RemoveMissing(originalNodes.Keys,_doc.DmmNodes.Select(n => n.Id));
        var preferred = _doc.DefaultDiagramId ?? (_before == null ? diagrams.FirstOrDefault()?.Id : null);
        if (_before?.DefaultDiagramId != preferred) Reference(_model,"DefaultDiagram",preferred);
        return !_changed && _doc.NativeModelXml != null ? _doc.NativeModelXml : WithDeclaration(_xml);
    }

    /// <summary>旧工作台的三种角色按图纸层次落到源文件数据库/转换过程或任务内输入/投影/输出。</summary>
    private static string NewType(string kind, string? diagram) => (kind, diagram) switch
    {
        ("Source","TransformationDiagram") => "DatabaseInput", ("Target","TransformationDiagram") => "DatabaseOutput",
        ("Transform","TransformationDiagram") => "DataProjection", ("Source" or "Target", _) => "Database",
        ("Transform", _) => "TransformationProcess", _ => kind
    };

    /// <summary>字段引用可能前向指向别的步骤；使用已经完成的标识表，按映射原序保留多来源字段。</summary>
    private void WriteColumns(XElement element, DmmNode n, DmmNode? original)
    {
        var originals = original?.Columns.ToDictionary(c => c.Id) ?? [];
        foreach (var c in n.Columns)
        {
            var e = _objects[c.Id];
            Place(e,element,"Columns",!originals.ContainsKey(c.Id));
            Set(e,"Name",c.Name); Set(e,"Code",c.Code); Set(e,"DataType",c.DataType); Set(e,"Length",c.Length);
            if (!originals.TryGetValue(c.Id,out var old) || old.IsMandatory != c.IsMandatory)
                Set(e,"DataStructureColumn.Mandatory",c.IsMandatory ? "1" : null);
            Set(e,"SourceExpression",c.SourceExpression);
            if (old == null || !old.SourceObjectIds.SequenceEqual(c.SourceObjectIds)) References(e,"SourceObjects",c.SourceObjectIds);
            if (old == null || !old.TargetObjectIds.SequenceEqual(c.TargetObjectIds)) References(e,"TargetObjects",c.TargetObjectIds);
        }
        RemoveMissing(originals.Keys,n.Columns.Select(c => c.Id));
        if (original != null && !original.Columns.Select(c => c.Id).SequenceEqual(n.Columns.Select(c => c.Id)))
        {
            foreach (var c in n.Columns) { var e = _objects[c.Id]; e.Remove(); Collection(element,"Columns").Add(e); }
        }
    }

    /// <summary>引用缺失的父对象不能悄悄变成模型根对象。</summary>
    private XElement Parent(string? id) => id == null ? _model : _objects.GetValueOrDefault(id) ?? throw new InvalidDataException($"DMM 找不到父对象 {id}。");

    /// <summary>新对象使用未占用的局部 Id；业务稳定标识与 XML 指针各自维护。</summary>
    private XElement Ensure(string id, string type)
    {
        if (_objects.TryGetValue(id,out var existing)) return existing;
        string key;
        do key = "o"+ ++_nextId; while (!_xmlIds.Add(key));
        var element = new XElement(O+type,new XAttribute("Id",key));
        Identity(element,id);
        return _objects[id] = element;
    }

    /// <summary>源文件 ObjectID 使用 GUID，工作台内部非 GUID 的稳定标识单独存储。</summary>
    private static void Identity(XElement e,string id)
    {
        var guid = PdmXmlExporter.FormatObjectId(id);
        Set(e,"ObjectID",guid);
        if (guid != id) Set(e,"AtomPD.Id",id);
    }

    /// <summary>值相同的属性保留原 XML，避免空字段、扩展配置或原始文本被无意改写。</summary>
    private static void Set(XElement e,string key,string? value)
    {
        var attr = e.Element(A+key);
        if (attr == null && string.IsNullOrEmpty(value) || attr?.Value == value) return;
        e.SetElementValue(A+key,value);
    }

    /// <summary>按原名获取或增加拥有集合。</summary>
    private static XElement Collection(XElement owner,string key)
    {
        if (owner.Element(C+key) is { } collection) return collection;
        var created = new XElement(C+key); owner.Add(created); return created;
    }

    /// <summary>已有对象在源文件集合原位更新；仅当用户实际移动归属时重新挂接。</summary>
    private static void Place(XElement e,XElement owner,string field,bool move)
    {
        if (!move && e.Parent != null || e.Parent?.Parent == owner && e.Parent.Name == C+field) return;
        if (e.Parent != null) e.Remove();
        Collection(owner,field).Add(e);
    }

    /// <summary>同步一个可为空的引用，已有相同引用保留原写法。</summary>
    private void Reference(XElement e,string field,string? id) => References(e,field,id == null ? [] : [id]);

    /// <summary>替换顺序相关的原生引用；不可解析的目标阻止输出损坏文件。</summary>
    private void References(XElement e,string field,IReadOnlyList<string> ids)
    {
        var old = e.Element(C+field);
        var targets = ids.Select(id => _objects.GetValueOrDefault(id) ?? throw new InvalidDataException($"DMM {field} 引用的对象 {id} 不存在。")).ToArray();
        if ((old?.Elements().Select(PdmXmlNamespaces.GetReferenceId) ?? []).SequenceEqual(targets.Select(t => (string?)t.Attribute("Id")))) return;
        if (targets.Length == 0) { old?.Remove(); return; }
        Collection(e,field).ReplaceNodes(targets.Select(t => new XElement(t.Name,new XAttribute("Ref",t.Attribute("Id")!.Value))));
    }

    /// <summary>删除原先已解析的对象并清理所有指向其自身或成员的本地引用，未知对象默认保留。</summary>
    private void RemoveMissing(IEnumerable<string> original,IEnumerable<string> current)
    {
        foreach (var id in original.Except(current))
        {
            if (!_objects.TryGetValue(id,out var e) || e.Parent == null) continue;
            var removed = e.DescendantsAndSelf().Where(Defined).Select(d => (string)d.Attribute("Id")!).ToHashSet();
            e.Remove();
            _model.Descendants().Where(r => (string?)r.Attribute("Ref") is { } key && removed.Contains(key)).Remove();
        }
    }
}
