using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Reporting;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Requirements;
using Modeling.Domain.Shared;
using Modeling.ModelXml.Export;

namespace Modeling.ModelXml.Parsing;

/// <summary>在原生需求文档、层级和追溯对象间读写。外部设计对象、书签、视图设置及富文本保存在原档中。</summary>
public static class RqmNativeFormat
{
    private static readonly XNamespace A = PdmXmlNamespaces.AttributeNs, C = PdmXmlNamespaces.CollectionNs, O = PdmXmlNamespaces.ObjectNs;
    private static string Field(XElement e, string key) => (string?)e.Element(A + key) ?? "";
    private static string Id(XElement e) => Field(e, "ObjectID") is { Length: > 0 } id ? id : PdmXmlExporter.FormatObjectId((string)e.Attribute("Id")!);
    private static bool IsDefinition(XElement e) => e.Name.Namespace == O && e.Attribute("Id") != null;
    private static string Name(XElement e) => Field(e, "Requirement.Title") is { Length: > 0 } title ? title
        : Field(e, "Name") is { Length: > 0 } name ? name : Field(e, "Code");

    public static PdmImportResult Read(XElement model, string sourceName)
    {
        var doc = new ModelDocument { Id = Id(model), DisplayName = Name(model), Kind = ModelKind.Requirements };
        var byId = model.DescendantsAndSelf().Where(IsDefinition).ToDictionary(e => (string)e.Attribute("Id")!);
        foreach (var e in byId.Values)
        {
            switch (e.Name.LocalName)
            {
                case "Requirement":
                    var raw = Field(e, "Description");
                    doc.Requirements.Add(new RequirementItem
                    {
                        Id = Id(e), Code = Field(e, "Code"), Title = Name(e), Description = RtfConditionText.TryRead(raw, out var text) ? text : raw,
                        Priority = Field(e, "Priority"), Status = Field(e, "Status"), Owner = Field(e, "Owner"), Risk = Field(e, "Risk"),
                        ParentId = e.Ancestors(O + "Requirement").FirstOrDefault() is { } parent ? Id(parent) : null
                    });
                    break;
                case "TraceabilityLink":
                    var owner = e.Ancestors().First(IsDefinition);
                    var targetRef = e.Element(C + "LinkedObject")?.Elements().FirstOrDefault();
                    string xmlId = (string?)targetRef?.Attribute("Ref") ?? "";
                    byId.TryGetValue(xmlId, out var target);
                    doc.RequirementTraceLinks.Add(new RequirementTraceLink
                    {
                        Id = Id(e), SourceId = Id(owner), TargetId = target == null ? xmlId : Id(target),
                        TargetKind = targetRef?.Name.LocalName ?? "", TargetName = target == null ? xmlId : Name(target),
                        LinkType = Field(e, "LinkType")
                    });
                    break;
                case "RequirementsDocumentView":
                case "TraceabilityMatrixView":
                    doc.Diagrams.Add(new Diagram { Id = Id(e), Name = Name(e), Kind = e.Name.LocalName == "RequirementsDocumentView"
                        ? DiagramKind.RequirementsDocument : DiagramKind.RequirementsTraceability });
                    break;
            }
        }
        var defaultRef = (string?)model.Element(C + "DefaultDiagram")?.Elements().FirstOrDefault()?.Attribute("Ref");
        if (defaultRef != null && byId.TryGetValue(defaultRef, out var defaultView)) doc.DefaultDiagramId = Id(defaultView);
        if (doc.Diagrams.Count == 0) doc.Diagrams.Add(new Diagram { Kind = DiagramKind.RequirementsDocument, Name = "需求文档" });
        return new PdmImportResult { Document = doc, ImportedTableCount = doc.Requirements.Count, ImportedForeignKeyCount = doc.RequirementTraceLinks.Count, ImportedDiagramCount = doc.Diagrams.Count };
    }

    public static string Write(ModelDocument document)
    {
        var original = document.NativeModelXml;
        XElement model = original == null ? EmptyModel(document) : ModelXmlInput.Read(original, "model.rqm", out _, out _) ??
            throw new InvalidOperationException("原始需求文档无法读取。");
        var xml = model.Document!;
        var byId = model.DescendantsAndSelf().Where(IsDefinition).ToDictionary(Id, StringComparer.OrdinalIgnoreCase);
        var xmlIds = xml.Descendants().Where(IsDefinition).Select(e => (string)e.Attribute("Id")!).ToHashSet();
        byId[document.Id] = model;
        int seq = 1;
        XElement Define(string type, string id, XElement parent, string collection)
        {
            if (byId.TryGetValue(id, out var existing)) return existing;
            while (!xmlIds.Add($"o{seq}")) seq++;
            var element = new XElement(O + type, new XAttribute("Id", $"o{seq++}"), new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(id)));
            AddChild(parent, collection, element);
            byId[id] = element;
            return element;
        }
        static void Set(XElement e, string field, string value)
        {
            if (Field(e, field) != value) e.SetElementValue(A + field, value);
        }
        Set(model, "Name", document.DisplayName);
        foreach (var r in document.Requirements) Define("Requirement", r.Id, model, "Requirements");
        foreach (var r in document.Requirements)
        {
            var e = byId[r.Id];
            var oldParent = e.Ancestors(O + "Requirement").FirstOrDefault();
            if (!string.Equals(oldParent == null ? null : Id(oldParent), r.ParentId, StringComparison.OrdinalIgnoreCase))
            {
                var parent = r.ParentId == null ? model : byId.GetValueOrDefault(r.ParentId) ?? throw new InvalidOperationException("找不到父需求。");
                if (parent == e || parent.Ancestors().Contains(e)) throw new InvalidOperationException("需求层级不能包含循环。");
                e.Remove();
                AddChild(parent, "Requirements", e);
            }
            Set(e, "Requirement.Title", r.Title);
            Set(e, "Code", r.Code);
            Set(e, "Priority", r.Priority);
            Set(e, "Status", r.Status);
            Set(e, "Risk", r.Risk);
            Set(e, "Owner", r.Owner);
            string raw = Field(e, "Description");
            string previous = RtfConditionText.TryRead(raw, out var text) ? text : raw;
            if (previous != r.Description) Set(e, "Description", RtfConditionText.Write(r.Description) ?? "");
        }
        foreach (var link in document.RequirementTraceLinks)
        {
            if (!byId.TryGetValue(link.SourceId, out var source) || !byId.TryGetValue(link.TargetId, out var target))
            {
                if (byId.ContainsKey(link.Id)) continue;
                throw new InvalidOperationException("需求追溯的来源或目标不存在。");
            }
            var e = Define("TraceabilityLink", link.Id, source, "TraceabilityLinks");
            string targetXml = (string)target.Attribute("Id")!;
            if ((string?)e.Element(C + "LinkedObject")?.Elements().FirstOrDefault()?.Attribute("Ref") != targetXml)
            {
                e.Element(C + "LinkedObject")?.Remove();
                e.Add(new XElement(C + "LinkedObject", new XElement(target.Name, new XAttribute("Ref", targetXml))));
            }
            Set(e, "LinkType", link.LinkType);
        }
        var retained = document.Requirements.Select(r => r.Id).Concat(document.RequirementTraceLinks.Select(l => l.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removedXml = new HashSet<string>();
        foreach (var item in byId.Where(p => (p.Value.Name == O + "Requirement" || p.Value.Name == O + "TraceabilityLink") && !retained.Contains(p.Key)))
        {
            foreach (var descendant in item.Value.DescendantsAndSelf().Where(IsDefinition)) removedXml.Add((string)descendant.Attribute("Id")!);
            if (item.Value.Parent != null) item.Value.Remove();
        }
        model.Descendants().Where(e => e.Attribute("Ref") is { } reference && removedXml.Contains(reference.Value)).Remove();
        foreach (var view in document.Diagrams.Where(d => d.Kind is DiagramKind.RequirementsDocument or DiagramKind.RequirementsTraceability))
        {
            bool matrix = view.Kind == DiagramKind.RequirementsTraceability;
            var e = Define(matrix ? "TraceabilityMatrixView" : "RequirementsDocumentView", view.Id, model, matrix ? "TraceabilityMatrixViews" : "DocumentViews");
            Set(e, "Name", view.Name);
            if (model.Element(C + "DefaultDiagram") == null || view.Id == document.DefaultDiagramId)
            {
                model.Element(C + "DefaultDiagram")?.Remove();
                model.Add(new XElement(C + "DefaultDiagram", new XElement(e.Name, new XAttribute("Ref", (string)e.Attribute("Id")!))));
            }
        }
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + xml;
    }

    private static void AddChild(XElement owner, string collection, XElement child)
    {
        var group = owner.Element(C + collection);
        if (group == null) owner.Add(group = new XElement(C + collection));
        group.Add(child);
    }

    private static XElement EmptyModel(ModelDocument doc)
    {
        string id = PdmXmlExporter.FormatObjectId(doc.Id);
        var model = new XElement(O + "Model", new XAttribute("Id","o2"), new XElement(A + "ObjectID", id), new XElement(A + "Name", doc.DisplayName), new XElement(A + "Code", doc.DisplayName));
        var header = new XProcessingInstruction("PowerDesigner", string.Join(" ", new XAttribute("AppLocale","UTF16"), new XAttribute("ID","{" + id + "}"),
            new XAttribute("Type","{DABA1E0A-0922-4B05-B7F0-B0BD7A73FD33}"), new XAttribute("signature","RQM_MODEL_XML"), new XAttribute("version","16.6.6.5643")));
        _ = new XDocument(header, new XElement("Model", new XAttribute(XNamespace.Xmlns+"a",A), new XAttribute(XNamespace.Xmlns+"c",C), new XAttribute(XNamespace.Xmlns+"o",O),
            new XElement(O+"RootObject", new XAttribute("Id","o1"), new XElement(A+"SessionID",Guid.Empty.ToString()),new XElement(C+"Children", model))));
        return model;
    }
}
