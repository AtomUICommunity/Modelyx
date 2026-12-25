using System.Xml.Linq;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.ModelXml.Export;

namespace Modeling.ModelXml.Parsing;

/// <summary>读写概念及逻辑 ER 图纸、实体符号、继承枢纽和按符号实例绑定的连线。</summary>
internal static class ErDiagramXml
{
    internal static void ReadNotes(IEnumerable<XElement> symbols, Diagram diagram, Dictionary<string, string>? endpoints = null)
    {
        var origin = diagram.PageOrigin ?? new DiagramPoint();
        foreach (var symbol in symbols.Where(s => s.Name == O + "NoteSymbol"))
        {
            var (x, y, width, height) = PdmTwoPassImporter.ParsePdmRect(Text(symbol, "Rect"), 0, 0);
            var note = new DiagramAnnotation
            {
                Id = Text(symbol, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                Text = Text(symbol, "Text") ?? string.Empty, X = origin.X + x, Y = origin.Y + y,
                Width = width, Height = height
            };
            diagram.Annotations.Add(note);
            if (endpoints != null && symbol.Attribute("Id") is { } id) endpoints[id.Value] = note.Id;
        }
    }

    private static readonly XNamespace O = PdmXmlNamespaces.ObjectNs;
    private static readonly XNamespace C = PdmXmlNamespaces.CollectionNs;
    private static readonly XNamespace A = PdmXmlNamespaces.AttributeNs;
    private const double Scale = DiagramPageSetup.DiagramUnitsPerPdmCoordinate;

    /// <summary>读出每张已保存图纸。只有旧文件没有图纸定义时才使用按对象生成的缺省图。</summary>
    internal static void Read(XElement model, ModelDocument document, Diagram fallback, Dictionary<string, string> entityIds,
        Dictionary<string, string> relationshipIds, List<ModelDiagnostic> diagnostics, string fileName)
    {
        bool conceptual = fallback.Kind == DiagramKind.ConceptualEr;
        string diagramType = conceptual ? "ConceptualDiagram" : "LogicalDiagram";
        Dictionary<string, string> inheritanceIds = ReadInheritances(model, document, entityIds, conceptual, out var branchIds);
        var definitions = model.Descendants(C + (diagramType + "s")).SelectMany(c => c.Elements(O + diagramType))
            .Where(e => e.Attribute("Id") != null).ToList();
        if (definitions.Count == 0)
        {
            document.Diagrams.Add(fallback);
            return;
        }
        var edgeTemplates = fallback.EdgeSymbols.ToDictionary(e => e.ModelRelationId);
        var templateNodes = fallback.NodeSymbols.ToDictionary(n => n.Id);
        var defaultId = Reference(model, "DefaultDiagram");
        // 默认打开的图纸与对象浏览器中的排列顺序相互独立。
        foreach (XElement definition in definitions)
        {
            Diagram diagram = new()
            {
                Id = Text(definition, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                Kind = fallback.Kind, Name = Text(definition, "Name") ?? diagramType, Description = Text(definition, "Comment") ?? "",
                PackageName = definition.Parent?.Parent?.Name == O + "Package" ? Text(definition.Parent.Parent, "Name") : null,
                PageSetup = PdmDiagramPageSetupReader.Read(definition),
                DisplayPreferences = ErRelationshipNotationXml.Read(definition)
            };
            ErEntityAttributeDisplayXml.Read(definition, diagram.DisplayPreferences);
            document.Diagrams.Add(diagram);
            if ((string?)definition.Attribute("Id") == defaultId) document.DefaultDiagramId = diagram.Id;
            var symbols = definition.Element(C + "Symbols")?.Elements().ToList() ?? [];
            Dictionary<string, DiagramNodeSymbol> nodes = new(StringComparer.Ordinal);
            foreach (XElement symbol in symbols.Where(s => s.Name == O + "EntitySymbol" || s.Name == O + "InheritanceSymbol"))
            {
                bool hub = symbol.Name == O + "InheritanceSymbol";
                if (symbol.Attribute("Id") is not {} symbolId
                    || !(hub ? inheritanceIds : entityIds).TryGetValue(Reference(symbol, "Object"), out string? modelId))
                {
                    ReportUnresolved(symbol);
                    continue;
                }
                var (x,y,width,height) = PdmTwoPassImporter.ParsePdmRect(Text(symbol, "Rect"), nodes.Count, 0);
                DiagramNodeSymbol node = new()
                {
                    ModelObjectId = modelId, Kind = hub ? DiagramSymbolKind.InheritanceHub
                        : conceptual ? DiagramSymbolKind.ConceptualEntity : DiagramSymbolKind.LogicalEntity,
                    X = x, Y = y, Width = width, Height = height, AccentColor = hub ? "#FA8C16" : conceptual ? "#08979C" : "#722ED1"
                };
                nodes.Add(symbolId.Value, node);
                diagram.NodeSymbols.Add(node);
            }
            double minX = nodes.Count == 0 ? 0 : nodes.Values.Min(n => n.X);
            double minY = nodes.Count == 0 ? 0 : nodes.Values.Min(n => n.Y);
            diagram.PageOrigin = new DiagramPoint(60 - minX, 60 - minY);
            var endpoints = nodes.ToDictionary(pair => pair.Key, pair => pair.Value.Id, StringComparer.Ordinal);
            ReadNotes(symbols, diagram, endpoints);
            foreach (DiagramNodeSymbol node in nodes.Values)
            {
                node.X += diagram.PageOrigin.X;
                node.Y += diagram.PageOrigin.Y;
            }
            foreach (XElement symbol in symbols.Where(s => s.Name == O + "RelationshipSymbol" || s.Name == O + "InheritanceLinkSymbol"
                || s.Name == O + "InheritanceRootLinkSymbol"))
            {
                bool relationship = symbol.Name == O + "RelationshipSymbol";
                if (!nodes.TryGetValue(Reference(symbol,"SourceSymbol"), out var source)
                    || !nodes.TryGetValue(Reference(symbol,"DestinationSymbol"), out var target)
                    || !(relationship ? relationshipIds : inheritanceIds).TryGetValue(Reference(symbol,"Object"), out string? relationId))
                {
                    ReportUnresolved(symbol);
                    continue;
                }
                DiagramEdgeSymbol edge = new() { StyleKind = symbol.Name == O + "InheritanceLinkSymbol" ? "InheritanceLink" : "Inheritance" };
                if (relationship && edgeTemplates.TryGetValue(relationId, out var template))
                {
                    edge = template.Clone();
                    edge.Id = Guid.NewGuid().ToString("N");
                    if (templateNodes[template.SourceNodeSymbolId].ModelObjectId != source.ModelObjectId)
                        (edge.SourceCardinality, edge.TargetCardinality) = (edge.TargetCardinality, edge.SourceCardinality);
                }
                edge.ModelRelationId = relationId;
                if (symbol.Name == O + "InheritanceLinkSymbol")
                    edge.NativeInheritanceLinkId = branchIds.GetValueOrDefault(Reference(symbol, "Object"));
                edge.SourceNodeSymbolId = source.Id;
                edge.TargetNodeSymbolId = target.Id;
                (edge.SourceAnchor, edge.TargetAnchor, edge.BendPoints) = PdmTwoPassImporter.ReadReferencePath(symbol, minX, minY);
                // 源文件关系图符从 Entity1（Object2）起笔。自引用无法通过两个实体标识反推角色。
                if (relationship && !conceptual && source.ModelObjectId == target.ModelObjectId)
                    edge.LogicalSourceIsParent = document.LogicalRelationships.First(r => r.Id == relationId).ParentIsEntityOne;
                diagram.EdgeSymbols.Add(edge);
                if (symbol.Attribute("Id") is { } edgeId) endpoints[edgeId.Value] = edge.Id;
            }
            // 批注可以指向实体或关系连线，须等所有图符解析完再绑定。
            if (conceptual)
            {
                foreach (var link in symbols.Where(s => s.Name == O + "NoteLinkSymbol"))
                {
                    if (!endpoints.TryGetValue(Reference(link, "SourceSymbol"), out var from) ||
                        !endpoints.TryGetValue(Reference(link, "DestinationSymbol"), out var to))
                    {
                        ReportUnresolved(link);
                        continue;
                    }
                    diagram.NoteLinks.Add(new NoteLinkSymbol
                    {
                        Id = Text(link, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                        SourceId = from, TargetId = to, Label = Text(link, "Text") ?? ""
                    });
                }
            }

            void ReportUnresolved(XElement symbol) => diagnostics.Add(new ModelDiagnostic(conceptual ? "CDM202" : "LDM202",
                DiagnosticSeverity.Warning, $"图纸“{diagram.Name}”的 {symbol.Name.LocalName} 缺少可解析的对象或端点引用。",
                diagram.Id, PdmXmlNamespaces.FormatLineLocation(symbol, fileName)));
        }
    }

    /// <summary>继承对象单独定义父类，每个 InheritanceLink 定义一个子类并为画布连线提供引用。</summary>
    private static Dictionary<string,string> ReadInheritances(XElement model, ModelDocument document, Dictionary<string,string> entityIds,
        bool conceptual, out Dictionary<string,string> branchIds)
    {
        branchIds = new(StringComparer.Ordinal);
        Dictionary<string,string> ids = new(StringComparer.Ordinal);
        var links = (model.Element(C + "InheritanceLinks")?.Elements(O + "InheritanceLink") ?? []).ToLookup(e => Reference(e, "Object1"));
        foreach (XElement obj in model.Element(C + "Inheritances")?.Elements(O + "Inheritance") ?? [])
        {
            if (obj.Attribute("Id") is not {} xmlId || !entityIds.TryGetValue(Reference(obj, "ParentEntity"), out string? parent)) continue;
            string id = Text(obj, "ObjectID") ?? Guid.NewGuid().ToString("N"), name = Text(obj, "Name") ?? "Inheritance";
            ids[xmlId.Value] = id;
            List<string> children = [];
            Dictionary<string, List<string>> childLinks = new(StringComparer.Ordinal);
            foreach (XElement link in links[xmlId.Value])
            {
                if (link.Attribute("Id") is {} linkId && entityIds.TryGetValue(Reference(link, "Object2"), out string? child))
                {
                    ids[linkId.Value] = id;
                    children.Add(child);
                    if (!childLinks.TryGetValue(child, out var branches)) childLinks[child] = branches = [];
                    string branchId = Text(link, "ObjectID") ?? BranchId(id, child, branches.Count);
                    branches.Add(branchId);
                    branchIds.Add(linkId.Value, branchId);
                }
            }
            if (conceptual)
                document.ConceptualInheritances.Add(new ConceptualInheritance { Id = id, Name = name, ParentEntityId = parent,
                    InheritAll = Text(obj, "InheritAll") != "0", ChildEntityIds = children, IsComplete = Text(obj, "BaseLogicalInheritance.Complete") == "1",
                    NativeChildLinkIds = childLinks, IsMutuallyExclusive = Text(obj, "MutuallyExclusive") != "0" });
            else
                document.LogicalInheritances.Add(new LogicalInheritance { Id = id, SourceObjectId = Text(obj, "ObjectID"),
                    Name = name, ParentEntityId = parent, InheritAll = Text(obj, "InheritAll") != "0", ChildEntityIds = children,
                    NativeChildLinkIds = childLinks });
        }
        return ids;
    }

    /// <summary>新建或缺少 ObjectID 的分支在两次导出时使用相同标识，不依赖 XML 节点编号。</summary>
    private static string BranchId(string hub, string child, int ordinal) =>
        PdmXmlExporter.FormatObjectId($"InheritanceLink/{hub}/{child}/{ordinal}");

    /// <summary>输出继承对象与每张图的完整符号成员，关系始终引用当前图上的实体符号实例。</summary>
    internal static IEnumerable<XElement> Write(ModelDocument document, bool conceptual, Dictionary<string,string> entityIds, Dictionary<string,string> relationshipIds)
    {
        int sequence = 0;
        string Next() => $"er{++sequence}";
        Dictionary<string,string> hubs = new(StringComparer.Ordinal);
        Dictionary<(string Hub,string Child),Dictionary<string,string>> links = [];
        var inheritanceCollection = new XElement(C + "Inheritances");
        var linkCollection = new XElement(C + "InheritanceLinks");
        var inheritances = conceptual
            ? document.ConceptualInheritances.Select(i => (i.Id, i.Name, i.ParentEntityId, i.ChildEntityIds, i.NativeChildLinkIds, i.InheritAll, Complete: (bool?)i.IsComplete, Exclusive: (bool?)i.IsMutuallyExclusive))
            : document.LogicalInheritances.Select(i => (i.Id, i.Name, i.ParentEntityId, i.ChildEntityIds, i.NativeChildLinkIds, i.InheritAll, Complete: (bool?)null, Exclusive: (bool?)null));
        foreach (var inheritance in inheritances)
        {
            if (!entityIds.TryGetValue(inheritance.ParentEntityId, out string? parent)) continue;
            string hubId = Next();
            hubs[inheritance.Id] = hubId;
            inheritanceCollection.Add(new XElement(O + "Inheritance", new XAttribute("Id", hubId),
                new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(inheritance.Id)), new XElement(A + "Name", inheritance.Name),
                new XElement(A + "Code", inheritance.Name),
                inheritance.InheritAll ? null : new XElement(A + "InheritAll", 0),
                inheritance.Complete is bool complete ? new XElement(A + "BaseLogicalInheritance.Complete", complete ? 1 : 0) : null,
                inheritance.Exclusive is bool exclusive ? new XElement(A + "MutuallyExclusive", exclusive ? 1 : 0) : null, Ref("ParentEntity","Entity",parent)));
            foreach (string child in inheritance.ChildEntityIds)
            {
                if (!entityIds.TryGetValue(child, out string? target)) continue;
                string link = Next();
                var key = (inheritance.Id, child);
                if (!links.TryGetValue(key, out var branches)) links[key] = branches = new(StringComparer.Ordinal);
                string branchId = inheritance.NativeChildLinkIds?.GetValueOrDefault(child)?.ElementAtOrDefault(branches.Count)
                    ?? BranchId(inheritance.Id, child, branches.Count);
                branches.Add(branchId, link);
                linkCollection.Add(new XElement(O + "InheritanceLink", new XAttribute("Id", link),
                    new XElement(A + "ObjectID", branchId), Ref("Object1","Inheritance",hubId), Ref("Object2","Entity",target)));
            }
        }
        if (inheritanceCollection.HasElements) yield return inheritanceCollection;
        if (linkCollection.HasElements) yield return linkCollection;
        var diagramType = conceptual ? "ConceptualDiagram" : "LogicalDiagram";
        var diagrams = new XElement(C + (diagramType + "s"));
        var kind = conceptual ? DiagramKind.ConceptualEr : DiagramKind.LogicalEr;
        var preferred = document.Diagrams.FirstOrDefault(d => d.Kind == kind && d.Id == document.DefaultDiagramId)
            ?? document.Diagrams.FirstOrDefault(d => d.Kind == kind);
        foreach (Diagram diagram in document.Diagrams.Where(d => d.Kind == kind))
        {
            string diagramId = Next();
            if (diagram == preferred) yield return Ref("DefaultDiagram", diagramType, diagramId);
            var origin = diagram.PageOrigin ?? new DiagramPoint();
            var symbols = new XElement(C + "Symbols");
            Dictionary<string, (string Type, string Id)> endpoints = new(StringComparer.Ordinal);
            foreach (var note in diagram.Annotations.Where(n => n.Kind == DiagramAnnotationKind.Note))
            {
                var noteId = Next();
                endpoints[note.Id] = ("NoteSymbol", noteId);
                symbols.Add(new XElement(O + "NoteSymbol", new XAttribute("Id", noteId),
                    conceptual ? new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(note.Id)) : null,
                    new XElement(A + "Text", note.Text),
                    new XElement(A + "Rect", $"({Point(note.X,note.Y + note.Height)},{Point(note.X + note.Width,note.Y)})")));
            }
            List<XElement> nodeDefinitions = [];
            Dictionary<string,(DiagramNodeSymbol Node,string Id,string Type)> nodes = new(StringComparer.Ordinal);
            foreach (DiagramNodeSymbol node in diagram.NodeSymbols)
            {
                bool hub = node.Kind == DiagramSymbolKind.InheritanceHub;
                if (!(hub ? hubs : entityIds).TryGetValue(node.ModelObjectId, out string? objectRef)) continue;
                string nodeType = hub ? "Inheritance" : "Entity", symbolId = Next();
                nodes[node.Id] = (node,symbolId,nodeType + "Symbol");
                endpoints[node.Id] = (nodeType + "Symbol", symbolId);
                nodeDefinitions.Add(new XElement(O + (nodeType + "Symbol"), new XAttribute("Id", symbolId),
                    new XElement(A + "Rect", $"({Point(node.X,node.Y + node.Height)},{Point(node.X + node.Width,node.Y)})"), Ref("Object",nodeType,objectRef)));
            }
            foreach (DiagramEdgeSymbol edge in diagram.EdgeSymbols)
            {
                if (!nodes.TryGetValue(edge.SourceNodeSymbolId, out var src) || !nodes.TryGetValue(edge.TargetNodeSymbolId, out var dst)) continue;
                string type, objectType, objectRef;
                if (relationshipIds.TryGetValue(edge.ModelRelationId, out string? rel))
                    (type,objectType,objectRef) = ("RelationshipSymbol","Relationship",rel);
                else if (hubs.TryGetValue(edge.ModelRelationId, out string? hubId))
                {
                    string entity = src.Node.Kind == DiagramSymbolKind.InheritanceHub ? dst.Node.ModelObjectId : src.Node.ModelObjectId;
                    if (links.TryGetValue((edge.ModelRelationId,entity), out var branches))
                    {
                        string? link = edge.NativeInheritanceLinkId is { } branch ? branches.GetValueOrDefault(branch) : null;
                        if (link == null && branches.Count > 1)
                            throw new InvalidOperationException("同一子实体存在多条继承分支，无法唯一确定图符引用，已停止保存。");
                        (type,objectType,objectRef) = ("InheritanceLinkSymbol","InheritanceLink",link ?? branches.Values.Single());
                    }
                    else (type,objectType,objectRef) = ("InheritanceRootLinkSymbol","Inheritance",hubId);
                }
                else continue;
                var bends = edge.BendPoints;
                var sourceCenter = new DiagramPoint(src.Node.X + src.Node.Width / 2,src.Node.Y + src.Node.Height / 2);
                var targetCenter = new DiagramPoint(dst.Node.X + dst.Node.Width / 2,dst.Node.Y + dst.Node.Height / 2);
                if (src.Id == dst.Id && bends.Count == 0 && edge.SourceAnchor == null && edge.TargetAnchor == null)
                {
                    double outerX = src.Node.X + src.Node.Width + 24;
                    bends = [new(outerX,sourceCenter.Y), new(outerX,src.Node.Y - 24), new(sourceCenter.X,src.Node.Y - 24)];
                }
                List<DiagramPoint> path = [edge.SourceAnchor ?? Anchor(src.Node,bends.FirstOrDefault() ?? targetCenter),
                    .. bends, edge.TargetAnchor ?? Anchor(dst.Node,bends.LastOrDefault() ?? sourceCenter)];
                if (!conceptual && src.Node.ModelObjectId == dst.Node.ModelObjectId &&
                    document.LogicalRelationships.FirstOrDefault(r => r.Id == edge.ModelRelationId) is { } self &&
                    self.ParentIsEntityOne != edge.LogicalSourceIsParent)
                {
                    // 把工作台的子端起笔顺序转为源文件的 Entity1 起笔，折点必须一起反转。
                    path.Reverse();
                    (src, dst) = (dst, src);
                }
                string edgeId = Next();
                endpoints[edge.Id] = (type, edgeId);
                symbols.Add(new XElement(O + type, new XAttribute("Id", edgeId),
                    new XElement(A + "Rect",$"({Point(path.Min(p=>p.X),path.Max(p=>p.Y))},{Point(path.Max(p=>p.X),path.Min(p=>p.Y))})"),
                    new XElement(A + "ListOfPoints", "(" + string.Join(",",path.Select(p => Point(p.X,p.Y))) + ")"),
                    Ref("SourceSymbol",src.Type,src.Id),Ref("DestinationSymbol",dst.Type,dst.Id),Ref("Object",objectType,objectRef)));
            }
            var diagramXml = new XElement(O + diagramType, new XAttribute("Id",diagramId), new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(diagram.Id)),
                new XElement(A + "Name", diagram.Name), new XElement(A + "Code", diagram.Name), new XElement(A + "Comment", diagram.Description));
            PdmXmlExporter.AddPageSetup(diagramXml, diagram.PageSetup);
            ErRelationshipNotationXml.Write(diagramXml, diagram);
            if (diagram.DisplayPreferences is { } preferences)
                ErEntityAttributeDisplayXml.Write(diagramXml, preferences);
            // 源文件在读入枢纽时自动生成缺失的父连接，已存在的连线必须先于枢纽写入。
            symbols.Add(nodeDefinitions);
            if (conceptual)
            {
                foreach (var link in diagram.NoteLinks)
                {
                    if (!endpoints.TryGetValue(link.SourceId, out var from) || !endpoints.TryGetValue(link.TargetId, out var to)) continue;
                    symbols.Add(new XElement(O + "NoteLinkSymbol", new XAttribute("Id", Next()),
                        new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(link.Id)),
                        new XElement(A + "Text", link.Label),
                        Ref("SourceSymbol", from.Type, from.Id), Ref("DestinationSymbol", to.Type, to.Id)));
                }
            }
            diagramXml.Add(symbols);
            diagrams.Add(diagramXml);

            string Point(double x,double y) => FormattableString.Invariant($"({Math.Round((x - origin.X) / Scale)},{Math.Round((origin.Y - y) / Scale)})");
        }
        if (diagrams.HasElements) yield return diagrams;
    }

    /// <summary>求从矩形中心朝相邻折点延伸到图形边缘的位置。</summary>
    private static DiagramPoint Anchor(DiagramNodeSymbol symbol, DiagramPoint toward)
    {
        double x = symbol.X + symbol.Width / 2, y = symbol.Y + symbol.Height / 2;
        double dx = toward.X - x, dy = toward.Y - y;
        double k = Math.Max(Math.Abs(dx) / Math.Max(1, symbol.Width / 2), Math.Abs(dy) / Math.Max(1, symbol.Height / 2));
        return k == 0 ? new DiagramPoint(x + symbol.Width / 2, y) : new DiagramPoint(x + dx / k, y + dy / k);
    }

    /// <summary>读取源文件对象属性的文本值。</summary>
    private static string? Text(XElement owner, string name) => PdmXmlNamespaces.GetAttributeText(owner,name);

    /// <summary>取单对象集合中首个对象引用。</summary>
    private static string Reference(XElement owner,string name) => (string?)owner.Element(C + name)?.Elements().FirstOrDefault()?.Attribute("Ref") ?? "";

    /// <summary>构造带有类型及 Ref 的源文件单对象集合。</summary>
    private static XElement Ref(string name,string type,string id) => new(C + name,new XElement(O + type,new XAttribute("Ref",id)));
}
