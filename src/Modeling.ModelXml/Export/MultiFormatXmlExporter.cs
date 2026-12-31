using System.Text;
using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Shared;
using Modeling.ModelXml.Parsing;

namespace Modeling.ModelXml.Export;

/// <summary>
/// 全家族原生 XML 反向导出器（覆盖 <c>.cdm</c>、<c>.ldm</c>、<c>.bpm</c>、<c>.oom</c> 与 <c>.prj</c>），
/// 严格写出标准 <c>xmlns:a="attribute"</c>、<c>xmlns:c="collection"</c>、<c>xmlns:o="object"</c> 命名空间结构。
/// </summary>
public sealed class MultiFormatXmlExporter : IMultiFormatXmlExporter
{
    private static readonly XNamespace A = PdmXmlNamespaces.AttributeNs;
    private static readonly XNamespace C = PdmXmlNamespaces.CollectionNs;
    private static readonly XNamespace O = PdmXmlNamespaces.ObjectNs;

    /// <summary>初始化 多格式导出器实例。</summary>
    public MultiFormatXmlExporter()
    {
    }

    /// <summary>导出概念数据模型为标准 <c>.cdm</c> XML（可由本工具多模型导入器无损重读）。</summary>
    /// <param name="document">多模型文档。</param>
    /// <returns>CDM XML 文本。</returns>
    public string ExportCdmXml(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        int seq = 1;
        Dictionary<string, string> diIds = new(StringComparer.Ordinal);
        Dictionary<string, string> entIds = new(StringComparer.Ordinal);

        XElement dataItemsCol = new(C + "DataItems");
        foreach (DataItem di in document.DataItems)
        {
            string xmlId = $"di{seq++}";
            diIds[di.Id] = xmlId;
            dataItemsCol.Add(new XElement(
                O + "DataItem",
                new XAttribute("Id", xmlId),
                new XElement(A + "ObjectID", di.SourceObjectId ?? di.Id),
                new XElement(A + "Name", di.DisplayName),
                new XElement(A + "Code", di.Code),
                new XElement(A + "Comment", di.Comment),
                ModelXmlDataType.Write(di.LogicalType, di.Length, di.Precision, di.Scale, di.RawDataType),
                di.DefaultValue is null ? null : new XElement(A + "DefaultValue", di.DefaultValue)));
        }

        XElement entitiesCol = new(C + "Entities");
        foreach (ConceptualEntity ent in document.ConceptualEntities)
        {
            string xmlId = $"e{seq++}";
            entIds[ent.Id] = xmlId;
            XElement attrsCol = new(C + "Attributes");
            List<string> primaryMembers = [];
            foreach (ConceptualAttribute attr in ent.Attributes)
            {
                string attrId = $"ea{seq++}";
                XElement attrEl = new(O + "EntityAttribute", new XAttribute("Id", attrId),
                    new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(attr.Id)),
                    new XElement(A + "BaseAttribute.Mandatory", attr.IsMandatory || attr.IsPrimaryIdentifier ? "1" : "0"));
                if (attr.IsPrimaryIdentifier) primaryMembers.Add(attrId);
                if (diIds.TryGetValue(attr.DataItemId, out string? diRef))
                {
                    attrEl.Add(new XElement(C + "DataItem", new XElement(O + "DataItem", new XAttribute("Ref", diRef))));
                }

                attrsCol.Add(attrEl);
            }

            entitiesCol.Add(new XElement(
                O + "Entity",
                new XAttribute("Id", xmlId),
                new XElement(A + "ObjectID", ent.SourceObjectId ?? ent.Id),
                new XElement(A + "Name", ent.DisplayName),
                new XElement(A + "Code", ent.Code),
                new XElement(A + "Comment", ent.Comment),
                ent.Generated ? null : new XElement(A + "Generated", 0),
                attrsCol, primaryMembers.Count == 0 ? null : IdentifierCollections([($"id{seq++}", $"PK_{ent.Code}", true, primaryMembers)])));
        }

        Dictionary<string, string> relationIds = new(StringComparer.Ordinal);
        XElement relsCol = new(C + "Relationships");
        foreach (ConceptualRelationship rel in document.ConceptualRelationships)
        {
            if (!entIds.TryGetValue(rel.EntityOneId, out string? e1) || !entIds.TryGetValue(rel.EntityTwoId, out string? e2)) continue;
            string relationId = $"rel{seq++}";
            relationIds[rel.Id] = relationId;
            relsCol.Add(new XElement(
                O + "Relationship",
                new XAttribute("Id", relationId),
                new XElement(A + "Name", rel.DisplayName),
                new XElement(A + "Code", rel.Code),
                new XElement(A + "Entity1ToEntity2RoleCardinality", CardinalityText(rel.OneToTwoCardinality)),
                new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(rel.SourceObjectId ?? rel.Id)),
                rel.IsDependent ? new XElement(A + "DependentRole", rel.DependentRole == "A" ? "A" : "B") : null,
                new XElement(A + "Entity2ToEntity1RoleCardinality", CardinalityText(rel.TwoToOneCardinality)),
                new XElement(A + "Entity1ToEntity2Role", rel.OneToTwoRole),
                new XElement(A + "Entity2ToEntity1Role", rel.TwoToOneRole),
                new XElement(A + "Comment", rel.Comment),
                new XElement(C + "Object1", new XElement(O + "Entity", new XAttribute("Ref", e2))),
                new XElement(C + "Object2", new XElement(O + "Entity", new XAttribute("Ref", e1)))));
        }

        return WrapModelRoot(document, "CDM", [dataItemsCol, entitiesCol, relsCol,
            .. ErDiagramXml.Write(document, true, entIds, relationIds)]);
    }

    /// <summary>导出逻辑数据模型为标准 <c>.ldm</c> XML。</summary>
    /// <param name="document">多模型文档。</param>
    /// <returns>LDM XML 文本。</returns>
    public string ExportLdmXml(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        int seq = 1;
        Dictionary<string, string> entIds = new(StringComparer.Ordinal);
        XElement entitiesCol = new(C + "Entities");
        foreach (LogicalEntity ent in document.LogicalEntities)
        {
            string xmlId = $"le{seq++}";
            entIds[ent.Id] = xmlId;
            XElement attrsCol = new(C + "Attributes");
            var attributeIds = new Dictionary<string, string>();
            foreach (LogicalAttribute attr in ent.Attributes)
            {
                string attributeId = $"la{seq++}";
                attributeIds.Add(attr.Id, attributeId);
                attrsCol.Add(new XElement(
                    O + "EntityAttribute",
                    new XAttribute("Id", attributeId),
                    new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(attr.Id)),
                    new XElement(A + "Name", attr.DisplayName),
                    new XElement(A + "Code", attr.Code),
                    new XElement(A + "Comment", attr.Comment),
                    new XElement(A + "LogicalAttribute.Mandatory", attr.IsMandatory ? "1" : "0"),
                    ModelXmlDataType.Write(attr.LogicalType, attr.Length, attr.Precision, attr.Scale, attr.RawDataType),
                    attr.DefaultValue is null ? null : new XElement(A + "DefaultValue", attr.DefaultValue)));
            }

            entitiesCol.Add(new XElement(
                O + "Entity",
                new XAttribute("Id", xmlId),
                new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(ent.SourceObjectId ?? ent.Id)),
                new XElement(A + "Name", ent.DisplayName),
                new XElement(A + "Code", ent.Code),
                new XElement(A + "Comment", ent.Comment),
                ent.Generated ? null : new XElement(A + "Generated", 0),
                attrsCol, IdentifierCollections(ent.Identifiers.Select(i => ($"id{seq++}", i.Name, i.IsPrimary, i.AttributeIds.Select(id => attributeIds[id]).ToList())))));
        }

        Dictionary<string, string> relationIds = new(StringComparer.Ordinal);
        XElement relsCol = new(C + "Relationships");
        foreach (LogicalRelationship rel in document.LogicalRelationships)
        {
            if (!entIds.TryGetValue(rel.ParentEntityId, out string? pRef) || !entIds.TryGetValue(rel.ChildEntityId, out string? cRef)) continue;
            string relationId = $"lr{seq++}";
            relationIds[rel.Id] = relationId;
            relsCol.Add(new XElement(
                O + "Relationship",
                new XAttribute("Id", relationId),
                new XElement(A + "Name", rel.DisplayName),
                new XElement(A + "Code", rel.Code),
                new XElement(A + "ObjectID", PdmXmlExporter.FormatObjectId(rel.SourceObjectId ?? rel.Id)),
                new XElement(A + "Entity1ToEntity2RoleCardinality", CardinalityText(rel.ParentIsEntityOne ? rel.ChildCardinality : rel.ParentCardinality)),
                new XElement(A + "Entity2ToEntity1RoleCardinality", CardinalityText(rel.ParentIsEntityOne ? rel.ParentCardinality : rel.ChildCardinality)),
                new XElement(A + "Entity1ToEntity2Role", rel.ParentIsEntityOne ? rel.ParentToChildRole : rel.ChildToParentRole),
                new XElement(A + "Entity2ToEntity1Role", rel.ParentIsEntityOne ? rel.ChildToParentRole : rel.ParentToChildRole),
                rel.IsIdentifying ? new XElement(A + "DependentRole", rel.ParentIsEntityOne ? "B" : "A") : null,
                new XElement(A + "AtomPD.ParentIsEntityOne", rel.ParentIsEntityOne ? "1" : "0"),
                new XElement(A + "Comment", rel.Comment),
                new XElement(C + "Object1", new XElement(O + "Entity", new XAttribute("Ref", rel.ParentIsEntityOne ? cRef : pRef))),
                new XElement(C + "Object2", new XElement(O + "Entity", new XAttribute("Ref", rel.ParentIsEntityOne ? pRef : cRef)))));
        }

        return WrapModelRoot(document, "LDM", [entitiesCol, relsCol,
            .. ErDiagramXml.Write(document, false, entIds, relationIds)]);
    }

    /// <summary>输出有序的标识成员，以及指向主标识对象的引用。</summary>
    private static IEnumerable<XElement> IdentifierCollections(IEnumerable<(string Id, string Name, bool Primary, List<string> Members)> definitions)
    {
        var identifiers = new XElement(C + "Identifiers");
        string? primaryId = null;
        foreach (var definition in definitions)
        {
            identifiers.Add(new XElement(O + "Identifier", new XAttribute("Id", definition.Id),
                new XElement(A + "Name", definition.Name), new XElement(A + "Code", definition.Name),
                new XElement(C + "Identifier.Attributes", definition.Members.Select(id => new XElement(O + "EntityAttribute", new XAttribute("Ref", id))))));
            if (definition.Primary) primaryId = definition.Id;
        }
        if (identifiers.HasElements) yield return identifiers;
        if (primaryId != null) yield return new XElement(C + "PrimaryIdentifier", new XElement(O + "Identifier", new XAttribute("Ref", primaryId)));
    }

    private static string CardinalityText(CardinalityKind kind) => kind switch
    {
        CardinalityKind.ExactlyOne => "1..1", CardinalityKind.ZeroOrOne => "0..1", CardinalityKind.OneOrMany => "1..n", _ => "0..n"
    };

    /// <summary>导出业务流程模型为标准 <c>.bpm</c> XML。</summary>
    /// <param name="document">多模型文档。</param>
    /// <returns>BPM XML 文本。</returns>
    public string ExportBpmXml(ModelDocument document) => new BehaviorModelXmlWriter(document, true).Write();

    /// <summary>导出面向对象模型为标准 <c>.oom</c> XML。</summary>
    /// <param name="document">多模型文档。</param>
    /// <returns>OOM XML 文本。</returns>
    public string ExportOomXml(ModelDocument document) => new BehaviorModelXmlWriter(document, false).Write();

    /// <summary>从模型快照重建 <c>.prj</c> 目录、成员及跨目录依赖，适用于新建工程和从 JSON 重新打开的工程。</summary>
    /// <param name="document">包含工程成员及依赖的文档快照。</param>
    /// <returns>可重新导入的工程 XML，成员保留原始位置与目标模型标识。</returns>
    /// <exception cref="ArgumentNullException">未提供文档。</exception>
    public string ExportPrjXml(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        int seq = 1;
        Dictionary<string, string> docIds = new(StringComparer.Ordinal);
        XElement project = new(O + "Project", new XElement(C + "ModelsAndFiles"));
        Dictionary<(XElement Parent, string Name), XElement> folders = [];
        foreach (ProjectDocumentItem item in document.ProjectDocuments)
        {
            // 文件夹仅在同一个父节点内按名称复用，避免不同分支的同名末级目录合并。
            var parent = project;
            foreach (string name in item.FolderPath)
            {
                if (!folders.TryGetValue((parent, name), out var folder))
                {
                    folder = new XElement(O + "ProjectFolder", new XAttribute("Id", $"pf{seq++}"),
                        new XElement(A + "Name", name), new XElement(A + "Code", name));
                    ProjectCollection(parent, "Folders").Add(folder);
                    folders.Add((parent, name), folder);
                }
                parent = folder;
            }

            // XML 局部 Id 在当前文件内分配，工程条目与被引用模型的全局标识分别保留。
            string xmlId = $"md{seq++}";
            docIds[item.Id] = xmlId;
            var member = new XElement(
                O + "ModelDocument",
                new XAttribute("Id", xmlId),
                new XElement(A + "ObjectID", item.SourceObjectId ?? PdmXmlExporter.FormatObjectId(item.Id)),
                new XElement(A + "Name", item.Name),
                new XElement(A + "Code", item.Name),
                new XElement(A + "Location", item.Location));
            // 旧工程允许位置不带后缀，回读时依靠单独登记的 Extension 识别模型类型。
            var extension = Path.GetExtension(Uri.UnescapeDataString(item.Location?.Trim() ?? "")).TrimStart('.');
            if (extension.Length == 0)
                extension = item.Kind switch
                {
                    ModelKind.Conceptual => "cdm", ModelKind.Logical => "ldm", ModelKind.Project => "prj",
                    ModelKind.BusinessProcess => "bpm", ModelKind.ObjectOriented => "oom", ModelKind.XmlSchema => "xsm",
                    ModelKind.EnterpriseArchitecture => "eam", ModelKind.Requirements => "rqm", ModelKind.DataMovement => "dmm",
                    _ => "pdm"
                };
            member.SetElementValue(A + "Extension", extension);
            member.SetElementValue(A + "ModelDocument.ModelID", item.ModelId);
            member.SetElementValue(A + "ModelClassID", item.ModelClassId);
            ProjectCollection(parent, "ModelsAndFiles").Add(member);
        }

        XElement depsCol = new(C + "DependencyLinks");
        foreach (ProjectDependencyLink dep in document.ProjectDependencies)
        {
            if (!docIds.TryGetValue(dep.SourceDocumentId, out string? sRef) || !docIds.TryGetValue(dep.TargetDocumentId, out string? tRef)) continue;
            depsCol.Add(new XElement(
                O + "DependencyLink",
                new XAttribute("Id", $"dl{seq++}"),
                new XElement(A + "ObjectID", dep.Id),
                new XElement(A + "Name", dep.DependencyType),
                new XElement(C + "Object1", new XElement(O + "ModelDocument", new XAttribute("Ref", sRef))),
                new XElement(C + "Object2", new XElement(O + "ModelDocument", new XAttribute("Ref", tRef)))));
        }

        return WrapModelRoot(document, "PRJ", [.. project.Elements(), depsCol]);
    }

    /// <summary>按需添加工程或虚拟目录下的集合，使同一目录中的所有成员和子目录分别归入唯一集合。</summary>
    /// <param name="parent">工程根节点或项目目录节点。</param>
    /// <param name="name">不带命名空间的集合名。</param>
    /// <returns>已挂载到父节点的原有集合或新集合。</returns>
    private static XElement ProjectCollection(XElement parent, string name)
    {
        if (parent.Element(C + name) is { } existing) return existing;
        XElement collection = new(C + name);
        parent.Add(collection);
        return collection;
    }

    /// <summary>按 标准根结构封装模型集合节点。</summary>
    private static string WrapModelRoot(ModelDocument document, string modelCode, params XElement[] collections)
    {
        string id = PdmXmlExporter.FormatObjectId(document.Id);
        XElement model = new(
            O + (modelCode == "PRJ" ? "Project" : "Model"),
            new XAttribute("Id", "o2"),
            new XElement(A + "ObjectID", id),
            new XElement(A + "Name", document.DisplayName),
            new XElement(A + "Code", document.DisplayName));
        if (modelCode is "CDM" or "LDM" && document.NativePdmTargets.Count > 0)
        {
            model.Add(new XElement(C + "TargetModels", document.NativePdmTargets.Select((link, index) =>
                new XElement(O + "TargetModel", new XAttribute("Id", $"pdmTarget{index}"),
                    new XElement(A + "TargetModelURL", link.Value),
                    new XElement(A + "TargetModelID", link.Key),
                    new XElement(A + "TargetModelClassID", "CDE44E21-9669-11D1-9914-006097355D9B")))));
        }
        foreach (XElement col in collections)
        {
            model.Add(col);
        }

        XElement root = new(
            "Model",
            new XAttribute(XNamespace.Xmlns + "a", A.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "c", C.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "o", O.NamespaceName),
            new XElement(O + "RootObject", new XAttribute("Id", "o1"), new XElement(A + "SessionID", Guid.Empty.ToString("D")), new XElement(C + "Children", model)));

        string type = modelCode switch
        {
            "CDM" => "{1E597170-9350-11D1-AB3C-0020AF71E433}",
            "LDM" => "{5F45F978-C4F3-4E35-A3FC-AF3318663A0F}",
            _ => "{FF4B6538-9856-42CF-B9B9-304ED370CEAA}"
        };
        string signature = modelCode == "PRJ" ? "PRJ_MODEL_XML" : modelCode + "_DATA_MODEL_XML";
        var header = new XProcessingInstruction("PowerDesigner", string.Join(" ", new XAttribute("AppLocale", "UTF16"),
            new XAttribute("ID", "{" + id + "}"), new XAttribute("Name", document.DisplayName),
            new XAttribute("Type", type), new XAttribute("signature", signature), new XAttribute("version", "16.6.6.5643")));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + new XDocument(header, root);
    }
}
