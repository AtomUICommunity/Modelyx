using System.Xml.Linq;
using Modeling.Domain.Documents;
using Modeling.ModelXml.Parsing;

namespace Modeling.ModelXml.Export;

/// <summary>以原工程的文件夹、依赖图和成员定义为底稿，更新工作台支持编辑的工程属性。</summary>
public static class NativeProjectChanges
{
    /// <summary>把项目名称、成员和依赖写回原 .prj 的定义位置，保留原生图纸、资源和文件夹。</summary>
    public static string Apply(string original, ModelDocument before, ModelDocument after)
    {
        XNamespace o = PdmXmlNamespaces.ObjectNs, a = PdmXmlNamespaces.AttributeNs, c = PdmXmlNamespaces.CollectionNs;
        var xml = new NativeXmlChanges(original);
        var project = xml.Document.Descendants(o + "Project").First(p => p.Attribute("Id") != null);
        var definitions = project.Descendants().Where(e => e.Attribute("Id") != null)
            .ToDictionary(e => e.Attribute("Id")!.Value, StringComparer.Ordinal);
        XElement Find(string? sourceId, string id) => sourceId != null ? definitions[sourceId] :
            definitions.Values.First(e => string.Equals(e.Element(a + "ObjectID")?.Value,
                PdmXmlExporter.FormatObjectId(id), StringComparison.OrdinalIgnoreCase));
        var oldMembers = before.ProjectDocuments.ToDictionary(item => item.Id);
        var oldDependencies = before.ProjectDependencies.ToDictionary(dep => dep.Id);
        var memberIds = new Dictionary<string, string>();
        var removed = new HashSet<string>(StringComparer.Ordinal);
        if (before.DisplayName != after.DisplayName) project.SetElementValue(a + "Name", after.DisplayName);
        foreach (var item in after.ProjectDocuments)
        {
            var old = oldMembers.GetValueOrDefault(item.Id);
            var node = old != null ? Find(old.SourceXmlId, old.Id) : new XElement(o + "ModelDocument", new XAttribute("Id", xml.NextId()));
            if (old == null)
            {
                var parent = project;
                foreach (string folder in item.FolderPath)
                {
                    var matches = parent.Elements(c + "Folders").Elements(o + "ProjectFolder")
                        .Where(f => f.Attribute("Id") != null && PdmXmlNamespaces.GetAttributeText(f, "Name") == folder)
                        .Take(2).ToArray();
                    if (matches.Length != 1)
                        throw new InvalidOperationException($"无法唯一定位项目目录“{folder}”，已停止保存。");
                    parent = matches[0];
                }
                node.SetElementValue(a + "ObjectID", PdmXmlExporter.FormatObjectId(item.Id));
                node.SetElementValue(a + "Name", item.Name);
                node.SetElementValue(a + "Code", item.Name);
                node.SetElementValue(a + "Location", item.Location);
                node.SetElementValue(a + "Extension", Path.GetExtension(item.Location).TrimStart('.'));
                node.SetElementValue(a + "ModelDocument.ModelID", item.ModelId);
                node.SetElementValue(a + "ModelClassID", item.ModelClassId);
                Collection(parent, c + "ModelsAndFiles").Add(node);
            }
            else
            {
                if (old.Name != item.Name) node.SetElementValue(a + "Name", item.Name);
                if (old.Location != item.Location) node.SetElementValue(a + "Location", item.Location);
            }
            memberIds.Add(item.Id, node.Attribute("Id")!.Value);
        }
        foreach (var item in before.ProjectDocuments.Where(item => !memberIds.ContainsKey(item.Id)))
            removed.Add(Find(item.SourceXmlId, item.Id).Attribute("Id")!.Value);

        foreach (var dep in after.ProjectDependencies)
        {
            var old = oldDependencies.GetValueOrDefault(dep.Id);
            var node = old != null ? Find(old.SourceXmlId, old.Id) : new XElement(o + "DependencyLink", new XAttribute("Id", xml.NextId()));
            if (old == null)
            {
                node.SetElementValue(a + "ObjectID", PdmXmlExporter.FormatObjectId(dep.Id));
                Collection(project, c + "DependencyLinks").Add(node);
            }
            if (old?.DependencyType != dep.DependencyType) node.SetElementValue(a + "DependencyLink.Type", dep.DependencyType);
            if (old?.SourceDocumentId != dep.SourceDocumentId)
                SetEndpoint(node, c + "InfluentObjects", c + "Object1", o + "ModelDocument", memberIds[dep.SourceDocumentId]);
            if (old?.TargetDocumentId != dep.TargetDocumentId)
                SetEndpoint(node, c + "DependentObjects", c + "Object2", o + "ModelDocument", memberIds[dep.TargetDocumentId]);
        }
        var retainedLinks = after.ProjectDependencies.Select(dep => dep.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var dep in before.ProjectDependencies.Where(dep => !retainedLinks.Contains(dep.Id)))
            removed.Add(Find(dep.SourceXmlId, dep.Id).Attribute("Id")!.Value);
        foreach (string id in removed) definitions[id].Remove();
        if (project.Descendants().Any(e => e.Attribute("Ref") is { } reference && removed.Contains(reference.Value)))
            throw new InvalidOperationException("删除项目成员或依赖会破坏工程的图纸引用，保存已停止。");
        return xml.Serialize();
    }

    /// <summary>取得当前容器的原集合，缺少时在规定的原生位置创建。</summary>
    private static XElement Collection(XElement parent, XName name)
    {
        if (parent.Element(name) is { } existing) return existing;
        XElement collection = new(name);
        parent.Add(collection);
        return collection;
    }

    /// <summary>更新依赖的指定端点，沿用源文件的端点集合格式和其他成员。</summary>
    private static void SetEndpoint(XElement link, XName standard, XName legacy, XName type, string id)
    {
        var collection = link.Element(standard) ?? link.Element(legacy) ?? Collection(link, standard);
        if (collection.Element(type) is { } endpoint) endpoint.SetAttributeValue("Ref", id);
        else collection.Add(new XElement(type, new XAttribute("Ref", id)));
    }
}
