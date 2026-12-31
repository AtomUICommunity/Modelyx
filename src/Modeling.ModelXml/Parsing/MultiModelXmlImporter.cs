using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>
/// 统一多模型 XML 导入器：自动识别 <c>.pdm</c>、<c>.cdm</c>、<c>.ldm</c> 与 <c>.prj</c> 文件，
/// 严格依据命名空间 URI（<c>attribute</c>/<c>collection</c>/<c>object</c>）执行两遍解析与 Ref 引用绑定。
/// </summary>
public sealed partial class MultiModelXmlImporter : IModelXmlImporter
{
    /// <summary>
    /// 初始化 多模型统一导入器实例。
    /// </summary>
    public MultiModelXmlImporter()
    {
    }

    /// <summary>校验待加入工程的模型并只读取登记信息，无需打开新的编辑会话。</summary>
    /// <param name="content">模型文件内容。</param>
    /// <param name="fileName">带扩展名的源文件名。</param>
    /// <returns>待设置引用位置和项目目录的成员。</returns>
    public static ProjectDocumentItem ReadProjectMember(string content, string fileName)
    {
        var model = ModelXmlInput.Read(content, fileName, out var kind, out var error)
            ?? throw new InvalidDataException(error!.Message);
        string? name = PdmXmlNamespaces.GetAttributeText(model, "Name");
        return new ProjectDocumentItem
        {
            Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(fileName) : name,
            Kind = kind,
            ModelId = PdmXmlNamespaces.GetAttributeText(model, "ObjectID") ?? ModelXmlInput.HeaderValue(model.Document!, "ID")?.Trim('{', '}'),
            ModelClassId = ModelXmlInput.HeaderValue(model.Document!, "Type")?.Trim('{', '}')
        };
    }

    /// <summary>
    /// 自动探测 XML 模型类型（PDM / CDM / LDM / PRJ）并执行对应两遍导入与兼容性诊断。
    /// </summary>
    /// <param name="xmlContent">XML 原文。</param>
    /// <param name="sourceName">来源文件名（用于诊断定位）。</param>
    /// <returns>包含转换文档、对象计数与诊断信息的导入结果。</returns>
    public PdmImportResult ImportFromXml(string xmlContent, string sourceName)
    {
        string safeSource = string.IsNullOrWhiteSpace(sourceName) ? "import.xml" : sourceName;
        XElement? model = ModelXmlInput.Read(xmlContent, safeSource, out ModelKind kind, out ModelDiagnostic? error);
        if (model is null)
        {
            PdmImportResult failed = new();
            failed.Diagnostics.Add(error!);
            return failed;
        }
        var imported = kind switch
        {
            ModelKind.XmlSchema => XsmNativeFormat.Read(model, safeSource),
            ModelKind.EnterpriseArchitecture => EamNativeFormat.Read(model, safeSource),
            ModelKind.Requirements => RqmNativeFormat.Read(model, safeSource),
            ModelKind.DataMovement => DmmNativeFormat.Read(model, safeSource),
            ModelKind.Project => ImportProjectXml(model, safeSource),
            ModelKind.Conceptual => ImportCdmXml(model, safeSource),
            ModelKind.Logical => ImportLdmXml(model, safeSource),
            ModelKind.BusinessProcess => ImportBehaviorXml(model, safeSource, kind),
            ModelKind.ObjectOriented => ImportBehaviorXml(model, safeSource, kind),
            _ => PdmTwoPassImporter.ImportModel(model, safeSource)
        };
        if (imported.Document is { } document && kind is ModelKind.XmlSchema or ModelKind.EnterpriseArchitecture or ModelKind.Requirements or ModelKind.DataMovement)
            document.NativeModelXml = xmlContent;
        if (imported.Document is { } source && kind is ModelKind.Conceptual or ModelKind.Logical)
        {
            foreach (var link in model.Element(PdmXmlNamespaces.CollectionNs + "TargetModels")?.Elements(PdmXmlNamespaces.ObjectNs + "TargetModel") ?? [])
            {
                string? url = PdmXmlNamespaces.GetAttributeText(link, "TargetModelURL");
                if (url?.EndsWith(".pdm", StringComparison.OrdinalIgnoreCase) == true &&
                    Guid.TryParse(PdmXmlNamespaces.GetAttributeText(link, "TargetModelID"), out var id) && id != Guid.Empty)
                    source.NativePdmTargets[id.ToString("D")] = url;
            }
        }
        return imported;
    }

    /// <summary>
    /// 两遍解析 概念数据模型（.cdm）：DataItem、Entity、EntityAttribute、Identifier、Relationship 与 ConceptualDiagram。
    /// </summary>
    /// <param name="modelElement">CDM Model 节点。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <returns>导入结果。</returns>
    private static PdmImportResult ImportCdmXml(XElement modelElement, string sourceName)
    {
        PdmImportResult result = new();
        ModelDocument document = new()
        {
            SchemaVersion = ModelDocument.CurrentSchemaVersion,
            Id = PdmXmlNamespaces.GetAttributeText(modelElement, "ObjectID") ?? Guid.NewGuid().ToString("N"),
            DisplayName = PdmXmlNamespaces.GetAttributeText(modelElement, "Name") ?? Path.GetFileNameWithoutExtension(sourceName),
            Kind = ModelKind.Conceptual
        };

        Dictionary<string, DataItem> dataItemByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, ConceptualEntity> entityByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, ConceptualAttribute> attrByXmlId = new(StringComparer.Ordinal);

        // 第一遍：收集 DataItems
        XElement? dataItemsCol = PdmXmlNamespaces.GetCollection(modelElement, "DataItems");
        if (dataItemsCol is not null)
        {
            foreach (XElement diElem in dataItemsCol.Elements(PdmXmlNamespaces.ObjectNs + "DataItem"))
            {
                string? xmlId = diElem.Attribute("Id")?.Value;
                if (string.IsNullOrWhiteSpace(xmlId))
                {
                    continue;
                }

                var dataType = ModelXmlDataType.Read(diElem);
                DataItem item = new()
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = PdmXmlNamespaces.GetAttributeText(diElem, "Name") ?? xmlId,
                    Code = PdmXmlNamespaces.GetAttributeText(diElem, "Code") ?? xmlId,
                    LogicalType = dataType.Type, RawDataType = dataType.Raw, Length = dataType.Length,
                    Precision = dataType.Precision, Scale = dataType.Scale,
                    DefaultValue = PdmXmlNamespaces.GetAttributeText(diElem, "DefaultValue"),
                    Comment = PdmXmlNamespaces.GetAttributeText(diElem, "Comment") ?? string.Empty,
                    SourceObjectId = PdmXmlNamespaces.GetAttributeText(diElem, "ObjectID") ?? xmlId
                };
                document.DataItems.Add(item);
                dataItemByXmlId[xmlId] = item;
            }
        }

        // 第一遍：收集 Entities 与 EntityAttributes
        XElement? entitiesCol = PdmXmlNamespaces.GetCollection(modelElement, "Entities");
        List<(XElement Element, ConceptualEntity Entity)> entityElements = [];
        if (entitiesCol is not null)
        {
            foreach (XElement entElem in entitiesCol.Elements(PdmXmlNamespaces.ObjectNs + "Entity"))
            {
                string? xmlId = entElem.Attribute("Id")?.Value;
                if (string.IsNullOrWhiteSpace(xmlId))
                {
                    continue;
                }

                ConceptualEntity entity = new()
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = PdmXmlNamespaces.GetAttributeText(entElem, "Name") ?? xmlId,
                    Code = PdmXmlNamespaces.GetAttributeText(entElem, "Code") ?? xmlId,
                    Generated = PdmXmlNamespaces.GetAttributeText(entElem, "Generated") != "0",
                    Comment = PdmXmlNamespaces.GetAttributeText(entElem, "Comment") ?? string.Empty,
                    SourceObjectId = PdmXmlNamespaces.GetAttributeText(entElem, "ObjectID") ?? xmlId
                };

                XElement? attrsCol = PdmXmlNamespaces.GetCollection(entElem, "Attributes");
                if (attrsCol is not null)
                {
                    foreach (XElement attrElem in attrsCol.Elements(PdmXmlNamespaces.ObjectNs + "EntityAttribute"))
                    {
                        string? attrXmlId = attrElem.Attribute("Id")?.Value;
                        string? diRef = PdmXmlNamespaces.GetCollection(attrElem, "DataItem")?
                            .Element(PdmXmlNamespaces.ObjectNs + "DataItem")?
                            .Attribute("Ref")?.Value;

                        if (!string.IsNullOrWhiteSpace(diRef) && dataItemByXmlId.TryGetValue(diRef, out DataItem? dataItem))
                        {
                            ConceptualAttribute cAttr = new()
                            {
                                Id = PdmXmlNamespaces.GetAttributeText(attrElem, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                                DataItemId = dataItem.Id,
                                IsMandatory = string.Equals(PdmXmlNamespaces.GetAttributeText(attrElem, "BaseAttribute.Mandatory"), "1", StringComparison.Ordinal)
                            };
                            entity.Attributes.Add(cAttr);
                            if (!string.IsNullOrWhiteSpace(attrXmlId))
                            {
                                attrByXmlId[attrXmlId] = cAttr;
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(diRef))
                        {
                            result.Diagnostics.Add(new ModelDiagnostic(
                                "CDM201",
                                DiagnosticSeverity.Warning,
                                $"概念实体“{entity.DisplayName}”引用了缺失的 DataItem Ref=\"{diRef}\"。",
                                entity.Id,
                                PdmXmlNamespaces.FormatLineLocation(attrElem, sourceName)));
                        }
                    }
                }

                document.ConceptualEntities.Add(entity);
                entityByXmlId[xmlId] = entity;
                entityElements.Add((entElem, entity));
            }
        }

        // 第二遍：绑定每个实体的主标识符（PrimaryIdentifier -> Identifier.Attributes）
        foreach ((XElement entElem, ConceptualEntity entity) in entityElements)
        {
            string? pkIdRef = PdmXmlNamespaces.GetCollection(entElem, "PrimaryIdentifier")?
                .Element(PdmXmlNamespaces.ObjectNs + "Identifier")?
                .Attribute("Ref")?.Value;

            XElement? idsCol = PdmXmlNamespaces.GetCollection(entElem, "Identifiers");
            if (idsCol is null || string.IsNullOrWhiteSpace(pkIdRef))
            {
                continue;
            }

            XElement? pkElem = idsCol.Elements(PdmXmlNamespaces.ObjectNs + "Identifier")
                .FirstOrDefault(el => string.Equals(el.Attribute("Id")?.Value, pkIdRef, StringComparison.Ordinal));
            XElement? pkAttrs = pkElem is null ? null : PdmXmlNamespaces.GetCollection(pkElem, "Identifier.Attributes");
            if (pkAttrs is null)
            {
                continue;
            }

            foreach (XElement attrRef in pkAttrs.Elements(PdmXmlNamespaces.ObjectNs + "EntityAttribute"))
            {
                string? refId = attrRef.Attribute("Ref")?.Value;
                if (!string.IsNullOrWhiteSpace(refId) && attrByXmlId.TryGetValue(refId, out ConceptualAttribute? ca))
                {
                    ca.IsPrimaryIdentifier = true;
                    ca.IsMandatory = true;
                }
            }
        }

        // 第二遍：解析 Relationships（支持 1:N 与 M:N）
        Dictionary<string, string> relationIds = new(StringComparer.Ordinal);
        XElement? relsCol = PdmXmlNamespaces.GetCollection(modelElement, "Relationships");
        if (relsCol is not null)
        {
            foreach (XElement relElem in relsCol.Elements(PdmXmlNamespaces.ObjectNs + "Relationship"))
            {
                string? obj1Ref = PdmXmlNamespaces.GetCollection(relElem, "Object1")?.Element(PdmXmlNamespaces.ObjectNs + "Entity")?.Attribute("Ref")?.Value;
                string? obj2Ref = PdmXmlNamespaces.GetCollection(relElem, "Object2")?.Element(PdmXmlNamespaces.ObjectNs + "Entity")?.Attribute("Ref")?.Value;

                if (string.IsNullOrWhiteSpace(obj1Ref) || string.IsNullOrWhiteSpace(obj2Ref)
                    || !entityByXmlId.TryGetValue(obj1Ref, out ConceptualEntity? e1)
                    || !entityByXmlId.TryGetValue(obj2Ref, out ConceptualEntity? e2))
                {
                    result.Diagnostics.Add(new ModelDiagnostic(
                        "CDM201",
                        DiagnosticSeverity.Warning,
                        $"概念关系“{PdmXmlNamespaces.GetAttributeText(relElem, "Name")}”存在无法解析的实体引用（Object1={obj1Ref}, Object2={obj2Ref}）。",
                        location: PdmXmlNamespaces.FormatLineLocation(relElem, sourceName)));
                    continue;
                }

                bool legacy = LegacyErOrder(modelElement, relElem);
                document.ConceptualRelationships.Add(new ConceptualRelationship
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = PdmXmlNamespaces.GetAttributeText(relElem, "Name") ?? "Relationship",
                    Code = PdmXmlNamespaces.GetAttributeText(relElem, "Code") ?? "REL",
                    EntityOneId = legacy ? e1.Id : e2.Id,
                    EntityTwoId = legacy ? e2.Id : e1.Id,
                    IsDependent = PdmXmlNamespaces.GetAttributeText(relElem, "DependentRole") is "A" or "B",
                    DependentRole = PdmXmlNamespaces.GetAttributeText(relElem, "DependentRole") ?? "B",
                    Comment = PdmXmlNamespaces.GetAttributeText(relElem, "Comment") ?? "",
                    OneToTwoCardinality = ParseCardinalityText(PdmXmlNamespaces.GetAttributeText(relElem, "Entity1ToEntity2RoleCardinality")),
                    TwoToOneCardinality = ParseCardinalityText(PdmXmlNamespaces.GetAttributeText(relElem, "Entity2ToEntity1RoleCardinality")),
                    OneToTwoRole = PdmXmlNamespaces.GetAttributeText(relElem, "Entity1ToEntity2Role") ?? string.Empty,
                    TwoToOneRole = PdmXmlNamespaces.GetAttributeText(relElem, "Entity2ToEntity1Role") ?? string.Empty,
                    SourceObjectId = PdmXmlNamespaces.GetAttributeText(relElem, "ObjectID")
                });
                if (relElem.Attribute("Id") is { } relationId) relationIds[relationId.Value] = document.ConceptualRelationships[^1].Id;
            }
        }

        // 生成可视化 CDM 图纸与连线符号
        Diagram cdmDiagram = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = $"CDM · {document.DisplayName}",
            Kind = DiagramKind.ConceptualEr,
            Description = $"从 {sourceName} 导入的概念数据模型视图"
        };

        Dictionary<string, DiagramNodeSymbol> symByEntityId = new(StringComparer.Ordinal);
        int idx = 0;
        foreach (ConceptualEntity entity in document.ConceptualEntities)
        {
            DiagramNodeSymbol sym = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = entity.Id,
                Kind = DiagramSymbolKind.ConceptualEntity,
                X = 64 + (idx % 3) * 308,
                Y = 64 + (idx / 3) * 224,
                Width = 248,
                Height = Math.Max(124, 52 + entity.Attributes.Count * 22),
                AccentColor = "#08979C"
            };
            cdmDiagram.NodeSymbols.Add(sym);
            symByEntityId[entity.Id] = sym;
            idx++;
        }

        foreach (ConceptualRelationship rel in document.ConceptualRelationships)
        {
            if (symByEntityId.TryGetValue(rel.EntityOneId, out DiagramNodeSymbol? s1)
                && symByEntityId.TryGetValue(rel.EntityTwoId, out DiagramNodeSymbol? s2))
            {
                cdmDiagram.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = rel.Id,
                    SourceNodeSymbolId = s1.Id,
                    TargetNodeSymbolId = s2.Id,
                    StyleKind = rel.IsManyToMany ? "CdmManyToMany" : "CdmRelation",
                    Label = rel.DisplayName,
                    SourceCardinality = FormatShortCard(rel.TwoToOneCardinality),
                    TargetCardinality = FormatShortCard(rel.OneToTwoCardinality)
                });
            }
        }

        ErDiagramXml.Read(modelElement, document, cdmDiagram,
            entityByXmlId.ToDictionary(p => p.Key, p => p.Value.Id, StringComparer.Ordinal), relationIds, result.Diagnostics, sourceName);

        result.Document = document;
        result.ImportedTableCount = document.ConceptualEntities.Count;
        result.ImportedColumnCount = document.DataItems.Count;
        result.ImportedForeignKeyCount = document.ConceptualRelationships.Count;
        result.ImportedDiagramCount = document.Diagrams.Count;
        result.ImportedSymbolCount = document.Diagrams.Sum(d => d.NodeSymbols.Count + d.EdgeSymbols.Count);
        return result;
    }

    /// <summary>
    /// 两遍解析 逻辑数据模型（.ldm）：Entity、EntityAttribute、Identifier、Relationship 与 LogicalDiagram。
    /// </summary>
    /// <param name="modelElement">LDM Model 节点。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <returns>导入结果。</returns>
    private static PdmImportResult ImportLdmXml(XElement modelElement, string sourceName)
    {
        PdmImportResult result = new();
        ModelDocument document = new()
        {
            SchemaVersion = ModelDocument.CurrentSchemaVersion,
            Id = PdmXmlNamespaces.GetAttributeText(modelElement, "ObjectID") ?? Guid.NewGuid().ToString("N"),
            DisplayName = PdmXmlNamespaces.GetAttributeText(modelElement, "Name") ?? Path.GetFileNameWithoutExtension(sourceName),
            Kind = ModelKind.Logical
        };

        Dictionary<string, LogicalEntity> entityByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, LogicalAttribute> attrByXmlId = new(StringComparer.Ordinal);

        XElement? entitiesCol = PdmXmlNamespaces.GetCollection(modelElement, "Entities");
        if (entitiesCol is not null)
        {
            foreach (XElement entElem in entitiesCol.Elements(PdmXmlNamespaces.ObjectNs + "Entity"))
            {
                string? xmlId = entElem.Attribute("Id")?.Value;
                if (string.IsNullOrWhiteSpace(xmlId))
                {
                    continue;
                }

                LogicalEntity entity = new()
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = PdmXmlNamespaces.GetAttributeText(entElem, "Name") ?? xmlId,
                    Code = PdmXmlNamespaces.GetAttributeText(entElem, "Code") ?? xmlId,
                    Generated = PdmXmlNamespaces.GetAttributeText(entElem, "Generated") != "0",
                    Comment = PdmXmlNamespaces.GetAttributeText(entElem, "Comment") ?? string.Empty,
                    SourceObjectId = PdmXmlNamespaces.GetAttributeText(entElem, "ObjectID") ?? xmlId
                };

                XElement? attrsCol = PdmXmlNamespaces.GetCollection(entElem, "Attributes");
                if (attrsCol is not null)
                {
                    foreach (XElement attrElem in attrsCol.Elements(PdmXmlNamespaces.ObjectNs + "EntityAttribute"))
                    {
                        string? attrXmlId = attrElem.Attribute("Id")?.Value;
                        var dataType = ModelXmlDataType.Read(attrElem);
                        LogicalAttribute la = new()
                        {
                            Id = PdmXmlNamespaces.GetAttributeText(attrElem, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                            DisplayName = PdmXmlNamespaces.GetAttributeText(attrElem, "Name") ?? "Attr",
                            Code = PdmXmlNamespaces.GetAttributeText(attrElem, "Code") ?? "Attr",
                            LogicalType = dataType.Type, RawDataType = dataType.Raw, Length = dataType.Length,
                            Precision = dataType.Precision, Scale = dataType.Scale,
                            DefaultValue = PdmXmlNamespaces.GetAttributeText(attrElem, "DefaultValue"),
                            Comment = PdmXmlNamespaces.GetAttributeText(attrElem, "Comment") ?? string.Empty,
                            IsMandatory = string.Equals(PdmXmlNamespaces.GetAttributeText(attrElem, "LogicalAttribute.Mandatory"), "1", StringComparison.Ordinal)
                        };
                        entity.Attributes.Add(la);
                        if (!string.IsNullOrWhiteSpace(attrXmlId))
                        {
                            attrByXmlId[attrXmlId] = la;
                        }
                    }
                }

                // 绑定主标识符
                string? pkRef = PdmXmlNamespaces.GetCollection(entElem, "PrimaryIdentifier")?
                    .Element(PdmXmlNamespaces.ObjectNs + "Identifier")?
                    .Attribute("Ref")?.Value;
                XElement? idsCol = PdmXmlNamespaces.GetCollection(entElem, "Identifiers");
                if (idsCol is not null)
                {
                    foreach (XElement idElem in idsCol.Elements(PdmXmlNamespaces.ObjectNs + "Identifier"))
                    {
                        string? idXmlId = idElem.Attribute("Id")?.Value;
                        List<string> colIds = PdmXmlNamespaces.GetCollection(idElem, "Identifier.Attributes")?
                            .Elements(PdmXmlNamespaces.ObjectNs + "EntityAttribute")
                            .Select(el => el.Attribute("Ref")?.Value)
                            .Where(r => r is not null && attrByXmlId.ContainsKey(r))
                            .Select(r => attrByXmlId[r!].Id)
                            .ToList() ?? [];

                        if (colIds.Count > 0)
                        {
                            entity.Identifiers.Add(new LogicalIdentifier
                            {
                                Id = Guid.NewGuid().ToString("N"),
                                Name = PdmXmlNamespaces.GetAttributeText(idElem, "Name") ?? $"PK_{entity.Code}",
                                IsPrimary = string.Equals(idXmlId, pkRef, StringComparison.Ordinal),
                                AttributeIds = colIds
                            });
                        }
                    }
                }

                document.LogicalEntities.Add(entity);
                entityByXmlId[xmlId] = entity;
            }
        }

        Dictionary<string, string> relationIds = new(StringComparer.Ordinal);
        XElement? relsCol = PdmXmlNamespaces.GetCollection(modelElement, "Relationships");
        if (relsCol is not null)
        {
            foreach (XElement relElem in relsCol.Elements(PdmXmlNamespaces.ObjectNs + "Relationship"))
            {
                string? obj1Ref = PdmXmlNamespaces.GetCollection(relElem, "Object1")?.Element(PdmXmlNamespaces.ObjectNs + "Entity")?.Attribute("Ref")?.Value;
                string? obj2Ref = PdmXmlNamespaces.GetCollection(relElem, "Object2")?.Element(PdmXmlNamespaces.ObjectNs + "Entity")?.Attribute("Ref")?.Value;
                if (string.IsNullOrWhiteSpace(obj1Ref) || string.IsNullOrWhiteSpace(obj2Ref)
                    || !entityByXmlId.TryGetValue(obj1Ref, out LogicalEntity? parent)
                    || !entityByXmlId.TryGetValue(obj2Ref, out LogicalEntity? child))
                {
                    continue;
                }

                var card12 = ParseCardinalityText(PdmXmlNamespaces.GetAttributeText(relElem, "Entity1ToEntity2RoleCardinality"));
                var card21 = ParseCardinalityText(PdmXmlNamespaces.GetAttributeText(relElem, "Entity2ToEntity1RoleCardinality"));
                string role12 = PdmXmlNamespaces.GetAttributeText(relElem, "Entity1ToEntity2Role") ?? "";
                string role21 = PdmXmlNamespaces.GetAttributeText(relElem, "Entity2ToEntity1Role") ?? "";
                string? dependent = PdmXmlNamespaces.GetAttributeText(relElem, "DependentRole");
                bool legacy = LegacyErOrder(modelElement, relElem);
                bool parentIsOne = legacy || (dependent switch
                {
                    "A" => false, "B" => true, _ => !(card12 is CardinalityKind.ExactlyOne or CardinalityKind.ZeroOrOne
                        && card21 is CardinalityKind.ZeroOrMany or CardinalityKind.OneOrMany)
                });
                if (dependent is not ("A" or "B") && PdmXmlNamespaces.GetAttributeText(relElem, "AtomPD.ParentIsEntityOne") is { } stored)
                    parentIsOne = stored == "1";
                if (!legacy && parentIsOne) (parent, child) = (child, parent);
                document.LogicalRelationships.Add(new LogicalRelationship
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = PdmXmlNamespaces.GetAttributeText(relElem, "Name") ?? "Relationship",
                    Code = PdmXmlNamespaces.GetAttributeText(relElem, "Code") ?? $"FK_{child.Code}_{parent.Code}",
                    ParentEntityId = parent.Id,
                    ChildEntityId = child.Id,
                    ParentCardinality = parentIsOne ? card21 : card12, ChildCardinality = parentIsOne ? card12 : card21,
                    ParentToChildRole = parentIsOne ? role12 : role21, ChildToParentRole = parentIsOne ? role21 : role12,
                    ParentIsEntityOne = parentIsOne, IsIdentifying = dependent is "A" or "B", Comment = PdmXmlNamespaces.GetAttributeText(relElem, "Comment") ?? "",
                    SourceObjectId = PdmXmlNamespaces.GetAttributeText(relElem, "ObjectID")
                });
                if (relElem.Attribute("Id") is { } relationId) relationIds[relationId.Value] = document.LogicalRelationships[^1].Id;
            }
        }

        Diagram ldmDiagram = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = $"LDM · {document.DisplayName}",
            Kind = DiagramKind.LogicalEr,
            Description = $"从 {sourceName} 导入的逻辑数据模型视图"
        };

        Dictionary<string, DiagramNodeSymbol> symMap = new(StringComparer.Ordinal);
        int idx = 0;
        foreach (LogicalEntity entity in document.LogicalEntities)
        {
            DiagramNodeSymbol sym = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                ModelObjectId = entity.Id,
                Kind = DiagramSymbolKind.LogicalEntity,
                X = 64 + (idx % 3) * 308,
                Y = 64 + (idx / 3) * 228,
                Width = 248,
                Height = Math.Max(128, 52 + entity.Attributes.Count * 22),
                AccentColor = "#722ED1"
            };
            ldmDiagram.NodeSymbols.Add(sym);
            symMap[entity.Id] = sym;
            idx++;
        }

        foreach (LogicalRelationship rel in document.LogicalRelationships)
        {
            if (symMap.TryGetValue(rel.ChildEntityId, out DiagramNodeSymbol? childSym)
                && symMap.TryGetValue(rel.ParentEntityId, out DiagramNodeSymbol? parentSym))
            {
                ldmDiagram.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = rel.Id,
                    SourceNodeSymbolId = childSym.Id,
                    TargetNodeSymbolId = parentSym.Id,
                    StyleKind = "LdmRelation",
                    Label = rel.DisplayName,
                    SourceCardinality = FormatShortCard(rel.ChildCardinality),
                    TargetCardinality = FormatShortCard(rel.ParentCardinality)
                });
            }
        }

        ErDiagramXml.Read(modelElement, document, ldmDiagram,
            entityByXmlId.ToDictionary(p => p.Key, p => p.Value.Id, StringComparer.Ordinal), relationIds, result.Diagnostics, sourceName);

        result.Document = document;
        result.ImportedTableCount = document.LogicalEntities.Count;
        result.ImportedColumnCount = document.LogicalEntities.Sum(e => e.Attributes.Count);
        result.ImportedForeignKeyCount = document.LogicalRelationships.Count;
        result.ImportedDiagramCount = document.Diagrams.Count;
        result.ImportedSymbolCount = document.Diagrams.Sum(d => d.NodeSymbols.Count + d.EdgeSymbols.Count);
        return result;
    }

    /// <summary>
    /// 两遍解析 多模型项目文件（.prj）：ModelDocument、DependencyLink 与 ProjectDiagram。
    /// </summary>
    /// <param name="projectElement">Project 节点。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <returns>导入结果。</returns>
    private static PdmImportResult ImportProjectXml(XElement projectElement, string sourceName)
    {
        PdmImportResult result = new();
        ModelDocument document = new()
        {
            SchemaVersion = ModelDocument.CurrentSchemaVersion,
            Id = PdmXmlNamespaces.GetAttributeText(projectElement, "ObjectID") ?? Guid.NewGuid().ToString("N"),
            DisplayName = PdmXmlNamespaces.GetAttributeText(projectElement, "Name") ?? Path.GetFileNameWithoutExtension(sourceName),
            Kind = ModelKind.Project
        };

        Dictionary<string, ProjectDocumentItem> docByXmlId = new(StringComparer.Ordinal);
        // 原生 .prj 允许模型文件全部位于多层 ProjectFolder，旧版工作台导出的定义则直接位于项目下。
        foreach (XElement filesCol in projectElement.Descendants(PdmXmlNamespaces.CollectionNs + "ModelsAndFiles")
                     .Where(col => col.Parent == projectElement || col.Parent?.Name == PdmXmlNamespaces.ObjectNs + "ProjectFolder"))
        {
            foreach (XElement docElem in filesCol.Elements(PdmXmlNamespaces.ObjectNs + "ModelDocument"))
            {
                string? xmlId = docElem.Attribute("Id")?.Value;
                if (string.IsNullOrWhiteSpace(xmlId))
                {
                    continue;
                }

                string? location = PdmXmlNamespaces.GetAttributeText(docElem, "Location");
                // 优先匹配双击时实际打开的文件，缺少后缀时使用工程登记的 Extension。
                string ext = Path.GetExtension(Uri.UnescapeDataString(location?.Trim() ?? string.Empty));
                if (ext.Length == 0) ext = PdmXmlNamespaces.GetAttributeText(docElem, "Extension") ?? string.Empty;
                ext = ext.Trim().TrimStart('.');
                ModelKind kind = ModelXmlInput.KindForExtension("." + ext.ToLowerInvariant());

                ProjectDocumentItem item = new()
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = PdmXmlNamespaces.GetAttributeText(docElem, "Name") ?? xmlId,
                    Location = location ?? $"{xmlId}.{ext}",
                    Kind = kind,
                    SourceObjectId = PdmXmlNamespaces.GetAttributeText(docElem, "ObjectID"),
                    ModelId = PdmXmlNamespaces.GetAttributeText(docElem, "ModelDocument.ModelID"),
                    ModelClassId = PdmXmlNamespaces.GetAttributeText(docElem, "ModelClassID"),
                    SourceXmlId = xmlId,
                    FolderPath = docElem.Ancestors(PdmXmlNamespaces.ObjectNs + "ProjectFolder").Reverse()
                        .Select(folder => PdmXmlNamespaces.GetAttributeText(folder, "Name") ?? "").ToArray()
                };
                document.ProjectDocuments.Add(item);
                docByXmlId[xmlId] = item;
            }
        }

        foreach (XElement depsCol in projectElement.Descendants(PdmXmlNamespaces.CollectionNs + "DependencyLinks")
            .Where(col => col.Parent == projectElement || col.Parent?.Name == PdmXmlNamespaces.ObjectNs + "ProjectFolder"))
        {
            foreach (XElement depElem in depsCol.Elements(PdmXmlNamespaces.ObjectNs + "DependencyLink"))
            {
                string? srcRef = (PdmXmlNamespaces.GetCollection(depElem, "InfluentObjects") ?? PdmXmlNamespaces.GetCollection(depElem, "Object1"))
                    ?.Element(PdmXmlNamespaces.ObjectNs + "ModelDocument")?.Attribute("Ref")?.Value;
                string? tgtRef = (PdmXmlNamespaces.GetCollection(depElem, "DependentObjects") ?? PdmXmlNamespaces.GetCollection(depElem, "Object2"))
                    ?.Element(PdmXmlNamespaces.ObjectNs + "ModelDocument")?.Attribute("Ref")?.Value;
                if (!string.IsNullOrWhiteSpace(srcRef) && !string.IsNullOrWhiteSpace(tgtRef)
                    && docByXmlId.TryGetValue(srcRef, out ProjectDocumentItem? srcDoc)
                    && docByXmlId.TryGetValue(tgtRef, out ProjectDocumentItem? tgtDoc))
                {
                    document.ProjectDependencies.Add(new ProjectDependencyLink
                    {
                        Id = PdmXmlNamespaces.GetAttributeText(depElem, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                        SourceXmlId = depElem.Attribute("Id")?.Value,
                        SourceDocumentId = srcDoc.Id,
                        TargetDocumentId = tgtDoc.Id,
                        DependencyType = PdmXmlNamespaces.GetAttributeText(depElem, "DependencyLink.Type")
                            ?? PdmXmlNamespaces.GetAttributeText(depElem, "Name") ?? "依赖"
                    });
                }
            }
        }

        Diagram prjDiagram = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = $"PRJ · {document.DisplayName}",
            Kind = DiagramKind.ProjectDependency,
            Description = $"从 {sourceName} 导入的多模型项目依赖图"
        };

        Dictionary<string, DiagramNodeSymbol> symMap = new(StringComparer.Ordinal);
        int idx = 0;
        foreach (ProjectDocumentItem item in document.ProjectDocuments)
        {
            var sym = item.CreateSymbol(idx++);
            prjDiagram.NodeSymbols.Add(sym);
            symMap[item.Id] = sym;
        }

        foreach (ProjectDependencyLink link in document.ProjectDependencies)
        {
            if (symMap.TryGetValue(link.SourceDocumentId, out DiagramNodeSymbol? srcSym)
                && symMap.TryGetValue(link.TargetDocumentId, out DiagramNodeSymbol? tgtSym))
            {
                prjDiagram.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = link.Id,
                    SourceNodeSymbolId = srcSym.Id,
                    TargetNodeSymbolId = tgtSym.Id,
                    StyleKind = "ProjectDependency",
                    Label = link.DependencyType
                });
            }
        }

        document.Diagrams.Add(prjDiagram);

        result.Document = document;
        result.ImportedTableCount = document.ProjectDocuments.Count;
        result.ImportedForeignKeyCount = document.ProjectDependencies.Count;
        result.ImportedDiagramCount = 1;
        result.ImportedSymbolCount = prjDiagram.NodeSymbols.Count + prjDiagram.EdgeSymbols.Count;
        return result;
    }


    /// <summary>
    /// 将 基数字符串（如 <c>0,n</c>、<c>1,n</c>、<c>1,1</c>、<c>0,1</c>）解析为标准基数枚举。
    /// </summary>
    /// <param name="raw">原始基数文本。</param>
    /// <returns>标准基数枚举。</returns>
    private static CardinalityKind ParseCardinalityText(string? raw) =>
        ErCardinality.Parse(raw) ?? CardinalityKind.ZeroOrMany;

    /// <summary>
    /// 格式化基数简写文本。
    /// </summary>
    /// <param name="kind">基数枚举。</param>
    /// <returns>短文本。</returns>
    private static string FormatShortCard(CardinalityKind kind)
    {
        return kind switch
        {
            CardinalityKind.ZeroOrOne => "0..1",
            CardinalityKind.ExactlyOne => "1..1",
            CardinalityKind.OneOrMany => "1..*",
            _ => "0..*"
        };
    }

}
