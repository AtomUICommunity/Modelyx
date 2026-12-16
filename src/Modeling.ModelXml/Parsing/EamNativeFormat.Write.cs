using System.Globalization;
using System.Xml.Linq;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.EnterpriseArchitecture;
using Modeling.ModelXml.Export;

namespace Modeling.ModelXml.Parsing;

public static partial class EamNativeFormat
{
    /// <summary>在原文档更新已编辑的定义、成员和几何；外部扩展、时间线设置和自定义图形继续由原文承载。</summary>
    public static string Write(ModelDocument document)
    {
        var xml = string.IsNullOrEmpty(document.NativeModelXml) ? Empty(document) : XDocument.Parse(document.NativeModelXml);
        var model = xml.Descendants(O + "Model").First(Definition);
        var original = Read(model, document.DisplayName).Document!;
        var oldNodes = original.EamNodes.ToDictionary(n => n.Id);
        var oldLinks = original.EamLinks.ToDictionary(l => l.Id);
        var oldDiagrams = original.Diagrams.ToDictionary(d => d.Id);
        var oldShapes = original.Diagrams.SelectMany(d => d.NodeSymbols).ToDictionary(s => s.Id);
        var oldEdges = original.Diagrams.SelectMany(d => d.EdgeSymbols).ToDictionary(s => s.Id);
        var known = oldNodes.Keys.Concat(oldLinks.Keys).Concat(oldDiagrams.Keys).Concat(oldShapes.Keys).Concat(oldEdges.Keys).ToHashSet();
        var all = model.Descendants().Where(Definition).ToArray();
        var elements = all.Where(e => known.Contains(Stable(e))).GroupBy(Stable).ToDictionary(g => g.Key, g => g.First());
        var usedIds = xml.Descendants().Select(LocalId).OfType<string>().ToHashSet();
        int next = usedIds.Count;
        var kept = new HashSet<string>();

        XElement Ensure(string id, string type, bool symbol = false)
        {
            kept.Add(id);
            if (elements.TryGetValue(id, out var old)) return old;
            string local;
            do { local = $"o{++next}"; } while (!usedIds.Add(local));
            var item = new XElement(O + type, new XAttribute("Id", local));
            if (!symbol) item.Add(new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(id)));
            item.Add(new XElement(A + "AtomPD.Id", id));
            return elements[id] = item;
        }

        XElement? Target(string? id) => id != null ? elements.GetValueOrDefault(id) : null;
        static void Attach(XElement e, XElement owner, string role)
        {
            if (e.Parent?.Parent == owner && e.Parent.Name == C + role) return;
            if (ReferenceEquals(owner, e) || owner.Ancestors().Contains(e))
                throw new InvalidDataException("企业架构的上级对象形成循环。");
            if (e.Parent != null) e.Remove();
            Collection(owner, role).Add(e);
        }
        static void Pointer(XElement e, string role, XElement? to)
        {
            var container = e.Element(C + role);
            if (LocalId(container?.Elements().FirstOrDefault()) == LocalId(to)) return;
            container?.Remove();
            if (to != null) e.Add(new XElement(C + role, new XElement(to.Name, new XAttribute("Ref", LocalId(to)!))));
        }

        foreach (var n in document.EamNodes) Ensure(n.Id, n.NativeType is { } type && Nodes.ContainsKey(type) ? type : DefaultNode(n.Layer));
        foreach (var l in document.EamLinks) Ensure(l.Id, l.NativeType is { } type && Links.Contains(type) ? type : Links.Contains(l.LinkType) ? l.LinkType : "ExtendedDependency");
        foreach (var d in document.Diagrams)
        {
            Ensure(d.Id, d.NativeDiagramType is { } type && Diagrams.Contains(type) ? type : "BusinessCommunicationDiagram");
            foreach (var s in d.NodeSymbols)
                Ensure(s.Id, s.NativeSymbolType ?? SymbolType(Target(s.ModelObjectId)?.Name.LocalName ?? "System"), true);
            foreach (var s in d.EdgeSymbols)
                Ensure(s.Id, s.NativeSymbolType ?? SymbolType(Target(s.ModelRelationId)?.Name.LocalName ?? "ExtendedDependency"), true);
        }
        var liveNodes = document.EamNodes.Select(n => n.Id).ToHashSet();

        foreach (var n in document.EamNodes)
        {
            var e = elements[n.Id];
            var old = oldNodes.GetValueOrDefault(n.Id);
            if (old == null || old.OwnerId != n.OwnerId || n.OwnerId != null && !liveNodes.Contains(n.OwnerId))
            {
                var owner = n.OwnerId != null && liveNodes.Contains(n.OwnerId) ? elements[n.OwnerId] : model;
                Attach(e, owner, MemberCollection(e.Name.LocalName, owner.Name.LocalName));
            }
            Set(e, "Name", n.Name, old?.Name);
            Set(e, "Code", n.Code, old?.Code);
            Set(e, "Stereotype", n.Stereotype, old?.Stereotype);
            Set(e, e.Element(A + "Comment") == null && e.Element(A + "Description") != null ? "Description" : "Comment", n.Description, old?.Description);
            if (n.Layer != (old?.Layer ?? Nodes[e.Name.LocalName])) e.SetElementValue(A + "AtomPD.Layer", n.Layer.ToString());
            if (n.ManagerId != old?.ManagerId) Pointer(e, "Person.Manager", Target(n.ManagerId));
            if (n.OrganizationUnitId != old?.OrganizationUnitId)
            {
                Target(old?.OrganizationUnitId)?.Element(C + "OrganizationUnit.People")?.Elements().Where(m => LocalId(m) == LocalId(e)).Remove();
                if (Target(n.OrganizationUnitId) is { } unit)
                    Collection(unit, "OrganizationUnit.People").Add(new XElement(e.Name, new XAttribute("Ref", LocalId(e)!)));
            }
        }
        foreach (var l in document.EamLinks)
        {
            var e = elements[l.Id];
            var old = oldLinks.GetValueOrDefault(l.Id);
            var source = Target(l.SourceNodeId);
            var target = Target(l.TargetNodeId);
            if (source == null || target == null || !liveNodes.Contains(l.SourceNodeId) || !liveNodes.Contains(l.TargetNodeId))
                throw new InvalidDataException($"企业架构连接“{l.Name}”缺少源或目标对象。");
            var type = e.Name.LocalName;
            var role = OwnerTarget(type);
            if (old == null || role != null && old.SourceNodeId != l.SourceNodeId)
                Attach(e, role == null ? model : source, MemberCollection(type, ""));
            if (role == null) Pointer(e, "Object1", source);
            Pointer(e, role ?? "Object2", target);
            Set(e, "Name", l.Name, old?.Name);
            Set(e, "Code", l.Code, old?.Code);
            if (l.LinkType != (old?.LinkType ?? type)) e.SetElementValue(A + "AtomPD.LinkType", l.LinkType);
        }
        foreach (var d in document.Diagrams)
        {
            var e = elements[d.Id];
            var old = oldDiagrams.GetValueOrDefault(d.Id);
            if (old == null || old.PackageId != d.PackageId) Attach(e, Target(d.PackageId) ?? model, e.Name.LocalName + "s");
            Set(e, "Name", d.Name, old?.Name);
            Set(e, "Comment", d.Description, old?.Description);
            if (old == null) Set(e, "Code", d.Name, null);
            var shapes = d.NodeSymbols.ToDictionary(s => s.Id);
            foreach (var s in d.NodeSymbols)
            {
                var symbol = elements[s.Id];
                var prior = oldShapes.GetValueOrDefault(s.Id);
                if (prior == null || prior.ParentSymbolId != s.ParentSymbolId || old?.NodeSymbols.All(p => p.Id != s.Id) != false)
                    Attach(symbol, Target(s.ParentSymbolId) ?? e, Target(s.ParentSymbolId) == null ? "Symbols" : "SubSymbols");
                Pointer(symbol, "Object", Target(s.ModelObjectId));
                if (prior == null || (prior.X, prior.Y, prior.Width, prior.Height) != (s.X, s.Y, s.Width, s.Height))
                    symbol.SetElementValue(A + "Rect", $"({Point(s.X, s.Y + s.Height)},{Point(s.X + s.Width, s.Y)})");
                if (s.AccentColor != prior?.AccentColor && s.AccentColor?.TrimStart('#') is { Length: 6 } rgb
                    && int.TryParse(rgb, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var color))
                    symbol.SetElementValue(A + "FillColor", ((color & 255) << 16) | (color & 0xff00) | ((color >> 16) & 255));
            }
            foreach (var s in d.EdgeSymbols)
            {
                var symbol = elements[s.Id];
                var prior = oldEdges.GetValueOrDefault(s.Id);
                if (prior == null || prior.ParentSymbolId != s.ParentSymbolId || old?.EdgeSymbols.All(p => p.Id != s.Id) != false)
                    Attach(symbol, Target(s.ParentSymbolId) ?? e, Target(s.ParentSymbolId) == null ? "Symbols" : "SubSymbols");
                Pointer(symbol, "Object", Target(s.ModelRelationId));
                Pointer(symbol, "SourceSymbol", Target(s.SourceNodeSymbolId));
                Pointer(symbol, "DestinationSymbol", Target(s.TargetNodeSymbolId));
                WriteEdgeGeometry(symbol, s, prior, shapes, oldShapes);
            }
        }
        // 只移除在原先投影中出现且被用户删除的对象。额外扩展、配置和外部引用按原样保留。
        var deletedIds = new HashSet<string>();
        foreach (var id in known.Except(kept))
            if (elements[id] is { Parent: not null } deleted)
            {
                foreach (var child in deleted.DescendantsAndSelf().Where(Definition)) deletedIds.Add(LocalId(child)!);
                deleted.Remove();
            }
        xml.Descendants().Where(e => e.Attribute("Ref") is { } attr && deletedIds.Contains(attr.Value)).Remove();
        Set(model, "Name", document.DisplayName, original.DisplayName);
        if (document.DefaultDiagramId != original.DefaultDiagramId || document.NativeModelXml == null)
            Pointer(model, "DefaultDiagram", Target(document.DefaultDiagramId ?? document.Diagrams.FirstOrDefault()?.Id));
        if (original.DisplayName != document.DisplayName && xml.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(p => p.Target == "PowerDesigner") is { } pi)
        {
            var fields = XElement.Parse("<Header " + pi.Data + "/>");
            fields.SetAttributeValue("Name", document.DisplayName);
            pi.Data = string.Join(" ", fields.Attributes());
        }
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + xml;
    }

    private static void Set(XElement item, string name, string? value, string? previous)
    {
        if (value != previous && (value?.Length > 0 || item.Element(A + name) != null)) item.SetElementValue(A + name, value);
    }

    private static XElement Collection(XElement e, string name)
    {
        if (e.Element(C + name) is { } existing) return existing;
        var collection = new XElement(C + name);
        e.Add(collection);
        return collection;
    }

    private static string DefaultNode(EamLayerKind layer) => layer switch
    {
        EamLayerKind.Business => "BusinessCapability", EamLayerKind.Data => "Database",
        EamLayerKind.Technology => "HardwareServer", _ => "System"
    };

    private static string MemberCollection(string type, string owner) => (type, owner) switch
    {
        ("OrganizationUnit", "OrganizationUnit") => "SubOrganizations", ("ArchitectureArea", "ArchitectureArea") => "SubAreas",
        ("Goal", "Goal") => "SubGoals", ("Site", "Site") => "SubSites", ("Program", "Program") => "SubPrograms",
        ("Person", _) => "People", ("Process", _) => "Processes", ("BusinessCapability", _) => "BusinessCapabilities",
        ("ExtendedDependency", _) => "ChildTraceabilityLinks", ("Shortcut", _) => "ExternalObjects", _ => type + "s"
    };

    private static string SymbolType(string type) => type switch
    {
        "BusinessCapability" => "BusinessFunctionSymbol", "Process" or "ProcessGroup" => "ConstrainedProcessSymbol",
        "Impact" or "Fulfillment" => type + "LinkSymbol", _ => type + "Symbol"
    };

    private static string Point(double x, double y) => FormattableString.Invariant(
        $"({Math.Round(x / DiagramPageSetup.DiagramUnitsPerPdmCoordinate)},{Math.Round(-y / DiagramPageSetup.DiagramUnitsPerPdmCoordinate)})");

    /// <summary>端点形状未移动时保留原生手调的首末接点，改变路径时仅替换工作台可编辑的折点。</summary>
    private static void WriteEdgeGeometry(XElement e, DiagramEdgeSymbol edge, DiagramEdgeSymbol? old,
        Dictionary<string, DiagramNodeSymbol> shapes, Dictionary<string, DiagramNodeSymbol> oldShapes)
    {
        if (!shapes.TryGetValue(edge.SourceNodeSymbolId, out var from) || !shapes.TryGetValue(edge.TargetNodeSymbolId, out var to)) return;
        bool Changed(DiagramNodeSymbol n) => !oldShapes.TryGetValue(n.Id, out var p) || (n.X,n.Y,n.Width,n.Height) != (p.X,p.Y,p.Width,p.Height);
        bool newStart = old?.SourceNodeSymbolId != from.Id || Changed(from);
        bool newEnd = old?.TargetNodeSymbolId != to.Id || Changed(to);
        if (!newStart && !newEnd && old != null && edge.BendPoints.Select(p => (p.X,p.Y)).SequenceEqual(old.BendPoints.Select(p => (p.X,p.Y)))) return;
        var path = Value(e, "ListOfPoints");
        var endpoints = System.Text.RegularExpressions.Regex.Matches(path ?? "", @"\(\s*-?[\d.]+\s*,\s*-?[\d.]+\s*\)");
        var start = !newStart && endpoints.Count > 1 ? endpoints[0].Value : Point(from.X + from.Width / 2, from.Y + from.Height / 2);
        var end = !newEnd && endpoints.Count > 1 ? endpoints[^1].Value : Point(to.X + to.Width / 2, to.Y + to.Height / 2);
        e.SetElementValue(A + "ListOfPoints", "(" + string.Join(",", edge.BendPoints.Select(p => Point(p.X,p.Y)).Prepend(start).Append(end)) + ")");
        var xs = edge.BendPoints.Select(p => p.X).Append(from.X + from.Width/2).Append(to.X + to.Width/2).ToArray();
        var ys = edge.BendPoints.Select(p => p.Y).Append(from.Y + from.Height/2).Append(to.Y + to.Height/2).ToArray();
        e.SetElementValue(A + "Rect", $"({Point(xs.Min(),ys.Max())},{Point(xs.Max(),ys.Min())})");
    }

    /// <summary>采用 EAM 模型 GUID、文件签名与标准根对象结构。</summary>
    private static XDocument Empty(ModelDocument doc)
    {
        string guid = PdmXmlExporter.FormatObjectId(doc.Id);
        var model = new XElement(O + "Model", new XAttribute("Id","o2"), new XElement(A + "ObjectID",guid),
            new XElement(A + "AtomPD.Id",doc.Id), new XElement(A + "Name",doc.DisplayName), new XElement(A + "Code",doc.DisplayName));
        var header = new XProcessingInstruction("PowerDesigner", string.Join(" ", new XAttribute("AppLocale","UTF16"),
            new XAttribute("ID","{" + guid + "}"), new XAttribute("Name",doc.DisplayName), new XAttribute("Type","{5215C79E-A9A1-4738-A627-36DA432EFE29}"),
            new XAttribute("signature","EAM_MODEL_XML"), new XAttribute("version","16.6.6.5643")));
        return new XDocument(header, new XElement("Model", new XAttribute(XNamespace.Xmlns+"a",A), new XAttribute(XNamespace.Xmlns+"c",C),
            new XAttribute(XNamespace.Xmlns+"o",O), new XElement(O+"RootObject",new XAttribute("Id","o1"),
                new XElement(A+"SessionID",Guid.Empty.ToString("D")),new XElement(C+"Children",model))));
    }
}
