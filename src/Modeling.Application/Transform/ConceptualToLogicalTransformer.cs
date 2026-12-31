using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Transform;

/// <summary>
/// 概念数据模型（CDM）向逻辑数据模型（LDM）正向转换器：
/// 展开可复用 DataItem 为逻辑属性、自动将 M:N 多对多关系拆解为关联中间实体并保留完整 <c>SourceObjectId</c> 血缘链。
/// </summary>
public sealed class ConceptualToLogicalTransformer : IConceptualToLogicalTransformer
{
    /// <summary>
    /// 初始化 CDM 到 LDM 正向转换器实例。
    /// </summary>
    public ConceptualToLogicalTransformer()
    {
    }

    /// <summary>
    /// 执行 CDM → LDM 正向转换并生成或更新逻辑 ER 可视化图纸。
    /// </summary>
    /// <param name="document">源多模型文档。</param>
    /// <returns>包含新生成或同步后 LDM 对象与逻辑图纸的文档副本。</returns>
    public ModelDocument Transform(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        ModelDocument target = document.Clone();
        if (target.ConceptualEntities.Count == 0)
        {
            return target;
        }

        Dictionary<string, LogicalEntity> cdmToLdmEntityMap = new(StringComparer.Ordinal);

        // 第一步：将每个 CDM 概念实体及绑定的 DataItem 转换为 LDM 逻辑实体、逻辑属性与主标识符
        foreach (ConceptualEntity cdmEntity in target.ConceptualEntities)
        {
            LogicalEntity? existing = target.LogicalEntities.FirstOrDefault(le =>
                string.Equals(le.SourceObjectId, cdmEntity.Id, StringComparison.Ordinal));

            LogicalEntity logicalEntity = existing ?? new LogicalEntity
            {
                Id = LogicalId(target.Id, "entity", cdmEntity.Id),
                SourceObjectId = cdmEntity.Id
            };

            logicalEntity.DisplayName = cdmEntity.DisplayName;
            logicalEntity.Code = string.IsNullOrWhiteSpace(cdmEntity.Code) ? cdmEntity.DisplayName : cdmEntity.Code;
            logicalEntity.Generated = cdmEntity.Generated;
            logicalEntity.Comment = cdmEntity.Comment;

            List<LogicalAttribute> attrs = [];
            List<string> primaryAttrIds = [];
            var reusedAttributeIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (ConceptualAttribute cdmAttr in cdmEntity.Attributes)
            {
                DataItem? dataItem = target.FindDataItem(cdmAttr.DataItemId);
                if (dataItem is null)
                {
                    continue;
                }

                string logicalCode = string.IsNullOrWhiteSpace(dataItem.Code) ? dataItem.DisplayName : dataItem.Code;
                // 旧文档的逻辑属性未保存绑定来源，首次同步用代码对齐，后续按稳定来源同步。
                var previous = logicalEntity.Attributes.FirstOrDefault(a => a.SourceObjectId == cdmAttr.Id)
                    ?? logicalEntity.Attributes.FirstOrDefault(a => string.IsNullOrEmpty(a.SourceObjectId) && !reusedAttributeIds.Contains(a.Id)
                        && string.Equals(a.Code, logicalCode, StringComparison.OrdinalIgnoreCase));
                LogicalAttribute lAttr = new()
                {
                    Id = previous?.Id ?? LogicalId(target.Id, "attribute", cdmAttr.Id),
                    SourceObjectId = cdmAttr.Id,
                    DisplayName = dataItem.DisplayName,
                    Code = logicalCode,
                    LogicalType = dataItem.LogicalType,
                    RawDataType = dataItem.RawDataType,
                    Length = dataItem.Length,
                    Precision = dataItem.Precision,
                    Scale = dataItem.Scale,
                    DefaultValue = dataItem.DefaultValue,
                    IsMandatory = cdmAttr.IsMandatory || cdmAttr.IsPrimaryIdentifier,
                    Comment = dataItem.Comment
                };

                reusedAttributeIds.Add(lAttr.Id);
                attrs.Add(lAttr);
                if (cdmAttr.IsPrimaryIdentifier)
                {
                    primaryAttrIds.Add(lAttr.Id);
                }
            }

            logicalEntity.Attributes = attrs;
            logicalEntity.Identifiers = primaryAttrIds.Count > 0
                ?
                [
                    new LogicalIdentifier
                    {
                        Id = logicalEntity.Identifiers.FirstOrDefault(i => i.IsPrimary)?.Id ?? LogicalId(target.Id, "pk", cdmEntity.Id),
                        Name = $"PK_{logicalEntity.Code}",
                        IsPrimary = true,
                        AttributeIds = primaryAttrIds
                    }
                ]
                : [];

            if (existing is null)
            {
                target.LogicalEntities.Add(logicalEntity);
            }

            cdmToLdmEntityMap[cdmEntity.Id] = logicalEntity;
        }

        // 第二步：转换概念关系；M:N 多对多关系自动拆解为关联中间实体 + 两条依赖标识关系
        List<LogicalEntity> newlyCreatedJoinEntities = [];
        foreach (ConceptualRelationship rel in target.ConceptualRelationships)
        {
            if (!cdmToLdmEntityMap.TryGetValue(rel.EntityOneId, out LogicalEntity? entityOne)
                || !cdmToLdmEntityMap.TryGetValue(rel.EntityTwoId, out LogicalEntity? entityTwo))
            {
                continue;
            }

            if (rel.IsManyToMany)
            {
                string joinCode = string.IsNullOrWhiteSpace(rel.Code)
                    ? $"{entityOne.Code}_{entityTwo.Code}"
                    : rel.Code;

                LogicalEntity? existingJoin = target.LogicalEntities.FirstOrDefault(le =>
                    string.Equals(le.SourceObjectId, rel.Id, StringComparison.Ordinal));

                LogicalEntity joinEntity = existingJoin ?? new LogicalEntity
                {
                    Id = LogicalId(target.Id, "join", rel.Id),
                    SourceObjectId = rel.Id
                };

                joinEntity.DisplayName = string.IsNullOrWhiteSpace(rel.DisplayName)
                    ? $"{entityOne.DisplayName}-{entityTwo.DisplayName}关联"
                    : $"{rel.DisplayName}关联";
                joinEntity.Code = joinCode;
                joinEntity.Comment = $"由 CDM 多对多关系“{rel.DisplayName}”自动拆解生成的中间关联实体";

                if (existingJoin is null)
                {
                    target.LogicalEntities.Add(joinEntity);
                }

                newlyCreatedJoinEntities.Add(joinEntity);

                UpsertLogicalRelationship(
                    target,
                    sourceId: $"{rel.Id}_left",
                    displayName: $"{entityOne.DisplayName}关联",
                    code: $"FK_{joinCode}_{entityOne.Code}",
                    parentId: entityOne.Id,
                    childId: joinEntity.Id,
                    parentCard: CardinalityKind.ExactlyOne,
                    childCard: CardinalityKind.ZeroOrMany,
                    isIdentifying: true);

                UpsertLogicalRelationship(
                    target,
                    sourceId: $"{rel.Id}_right",
                    displayName: $"{entityTwo.DisplayName}关联",
                    code: $"FK_{joinCode}_{entityTwo.Code}",
                    parentId: entityTwo.Id,
                    childId: joinEntity.Id,
                    parentCard: CardinalityKind.ExactlyOne,
                    childCard: CardinalityKind.ZeroOrMany,
                    isIdentifying: true);
            }
            else
            {
                // 决定 1 端为父实体、多端为子实体
                bool oneIsParent = rel.TwoToOneCardinality is CardinalityKind.ZeroOrOne or CardinalityKind.ExactlyOne;
                LogicalEntity parent = oneIsParent ? entityOne : entityTwo;
                LogicalEntity child = oneIsParent ? entityTwo : entityOne;

                UpsertLogicalRelationship(
                    target,
                    sourceId: rel.Id,
                    displayName: rel.DisplayName,
                    code: string.IsNullOrWhiteSpace(rel.Code) ? $"FK_{child.Code}_{parent.Code}" : rel.Code,
                    parentId: parent.Id,
                    childId: child.Id,
                    parentCard: oneIsParent ? rel.TwoToOneCardinality : rel.OneToTwoCardinality,
                    childCard: oneIsParent ? rel.OneToTwoCardinality : rel.TwoToOneCardinality,
                    isIdentifying: rel.IsDependent);
            }
        }

        // 第三步：同步实体继承关系
        foreach (ConceptualInheritance inh in target.ConceptualInheritances)
        {
            if (!cdmToLdmEntityMap.TryGetValue(inh.ParentEntityId, out LogicalEntity? parentLdm))
            {
                continue;
            }

            List<string> childLdmIds = inh.ChildEntityIds
                .Where(cid => cdmToLdmEntityMap.ContainsKey(cid))
                .Select(cid => cdmToLdmEntityMap[cid].Id)
                .ToList();

            if (childLdmIds.Count == 0)
            {
                continue;
            }

            LogicalInheritance? existingInh = target.LogicalInheritances.FirstOrDefault(li =>
                string.Equals(li.SourceObjectId, inh.Id, StringComparison.Ordinal));
            if (existingInh is null)
            {
                target.LogicalInheritances.Add(new LogicalInheritance
                {
                    Id = LogicalId(target.Id, "inheritance", inh.Id),
                    Name = inh.Name,
                    ParentEntityId = parentLdm.Id,
                    ChildEntityIds = childLdmIds,
                    SourceObjectId = inh.Id,
                    InheritAll = inh.InheritAll,
                    GenerationMode = inh.GenerationMode
                });
            }
            else
            {
                existingInh.Name = inh.Name;
                existingInh.ParentEntityId = parentLdm.Id;
                existingInh.ChildEntityIds = childLdmIds;
                existingInh.InheritAll = inh.InheritAll;
                existingInh.GenerationMode = inh.GenerationMode;
            }
        }

        // 第四步：生成或更新可视化 LDM 图纸
        Diagram? ldmDiagram = target.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.LogicalEr);
        if (ldmDiagram is null)
        {
            ldmDiagram = new Diagram
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "LDM · 逻辑数据模型图",
                Kind = DiagramKind.LogicalEr,
                Description = "由 CDM 概念数据模型自动转换生成的逻辑 ER 视图"
            };
            target.Diagrams.Add(ldmDiagram);
        }

        List<LogicalEntity> allConverted = [.. cdmToLdmEntityMap.Values, .. newlyCreatedJoinEntities];
        int idx = 0;
        foreach (LogicalEntity le in allConverted)
        {
            if (!ldmDiagram.NodeSymbols.Any(n => string.Equals(n.ModelObjectId, le.Id, StringComparison.Ordinal)))
            {
                ldmDiagram.NodeSymbols.Add(new DiagramNodeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelObjectId = le.Id,
                    Kind = DiagramSymbolKind.LogicalEntity,
                    X = 64 + (idx % 3) * 308,
                    Y = 64 + (idx / 3) * 232,
                    Width = 248,
                    Height = Math.Max(132, 54 + le.Attributes.Count * 22),
                    AccentColor = "#722ED1"
                });
            }

            idx++;
        }

        // 为逻辑关系补全连线符号
        foreach (LogicalRelationship lrel in target.LogicalRelationships)
        {
            DiagramNodeSymbol? childSym = ldmDiagram.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, lrel.ChildEntityId, StringComparison.Ordinal));
            DiagramNodeSymbol? parentSym = ldmDiagram.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, lrel.ParentEntityId, StringComparison.Ordinal));
            if (childSym is not null && parentSym is not null
                && !ldmDiagram.EdgeSymbols.Any(e => string.Equals(e.ModelRelationId, lrel.Id, StringComparison.Ordinal)))
            {
                ldmDiagram.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = lrel.Id,
                    SourceNodeSymbolId = childSym.Id,
                    TargetNodeSymbolId = parentSym.Id,
                    StyleKind = "LdmRelation",
                    Label = lrel.DisplayName,
                    SourceCardinality = FormatCardinality(lrel.ChildCardinality),
                    TargetCardinality = FormatCardinality(lrel.ParentCardinality)
                });
            }
        }

        // 为逻辑继承补全 ISA 枢纽节点与泛化/特化连线符号
        foreach (LogicalInheritance linh in target.LogicalInheritances)
        {
            DiagramNodeSymbol? parentSym = ldmDiagram.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, linh.ParentEntityId, StringComparison.Ordinal));
            List<DiagramNodeSymbol> childSyms = linh.ChildEntityIds
                .Select(cid => ldmDiagram.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, cid, StringComparison.Ordinal)))
                .Where(s => s is not null)
                .Cast<DiagramNodeSymbol>()
                .ToList();
            if (parentSym is null || childSyms.Count == 0) continue;

            DiagramNodeSymbol? hubSym = ldmDiagram.NodeSymbols.FirstOrDefault(n =>
                n.Kind == DiagramSymbolKind.InheritanceHub && string.Equals(n.ModelObjectId, linh.Id, StringComparison.Ordinal));
            if (hubSym is null)
            {
                double avgChildX = childSyms.Average(c => c.X + c.Width / 2.0);
                double avgChildY = childSyms.Average(c => c.Y + c.Height / 2.0);
                hubSym = new DiagramNodeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelObjectId = linh.Id,
                    Kind = DiagramSymbolKind.InheritanceHub,
                    X = (parentSym.X + parentSym.Width / 2.0 + avgChildX) / 2.0 - 38,
                    Y = (parentSym.Y + parentSym.Height / 2.0 + avgChildY) / 2.0 - 22,
                    Width = 76,
                    Height = 44,
                    AccentColor = "#D97706"
                };
                ldmDiagram.NodeSymbols.Add(hubSym);
            }

            if (!ldmDiagram.EdgeSymbols.Any(e => string.Equals(e.ModelRelationId, linh.Id, StringComparison.Ordinal) && e.StyleKind == "Inheritance"))
            {
                ldmDiagram.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = linh.Id,
                    SourceNodeSymbolId = hubSym.Id,
                    TargetNodeSymbolId = parentSym.Id,
                    StyleKind = "Inheritance",
                    Label = linh.Name
                });
            }

            foreach (DiagramNodeSymbol cSym in childSyms)
            {
                if (!ldmDiagram.EdgeSymbols.Any(e => string.Equals(e.ModelRelationId, linh.Id, StringComparison.Ordinal)
                    && string.Equals(e.SourceNodeSymbolId, cSym.Id, StringComparison.Ordinal)
                    && string.Equals(e.TargetNodeSymbolId, hubSym.Id, StringComparison.Ordinal)))
                {
                    ldmDiagram.EdgeSymbols.Add(new DiagramEdgeSymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ModelRelationId = linh.Id,
                        SourceNodeSymbolId = cSym.Id,
                        TargetNodeSymbolId = hubSym.Id,
                        StyleKind = "InheritanceLink"
                    });
                }
            }
        }

        return target;
    }

    /// <summary>
    /// 按源对象标识更新或新增一条逻辑关系记录。
    /// </summary>
    /// <param name="target">目标文档。</param>
    /// <param name="sourceId">源 CDM 关系标识。</param>
    /// <param name="displayName">关系显示名。</param>
    /// <param name="code">关系编码。</param>
    /// <param name="parentId">父逻辑实体标识。</param>
    /// <param name="childId">子逻辑实体标识。</param>
    /// <param name="parentCard">父端基数。</param>
    /// <param name="childCard">子端基数。</param>
    /// <param name="isIdentifying">是否为标识依赖关系。</param>
    private static void UpsertLogicalRelationship(
        ModelDocument target,
        string sourceId,
        string displayName,
        string code,
        string parentId,
        string childId,
        CardinalityKind parentCard,
        CardinalityKind childCard,
        bool isIdentifying)
    {
        LogicalRelationship? existing = target.LogicalRelationships.FirstOrDefault(r =>
            string.Equals(r.SourceObjectId, sourceId, StringComparison.Ordinal));

        if (existing is null)
        {
            target.LogicalRelationships.Add(new LogicalRelationship
            {
                Id = LogicalId(target.Id, "relation", sourceId),
                DisplayName = displayName,
                Code = code,
                ParentEntityId = parentId,
                ChildEntityId = childId,
                ParentCardinality = parentCard,
                ChildCardinality = childCard,
                IsIdentifying = isIdentifying,
                SourceObjectId = sourceId
            });
        }
        else
        {
            existing.DisplayName = displayName;
            existing.Code = code;
            existing.ParentEntityId = parentId;
            existing.ChildEntityId = childId;
            existing.ParentCardinality = parentCard;
            existing.ChildCardinality = childCard;
            existing.IsIdentifying = isIdentifying;
        }
    }

    /// <summary>
    /// 将基数枚举格式化为标准 ER 记号（0..1 / 1..1 / 0..* / 1..*）。
    /// </summary>
    /// <param name="kind">基数枚举。</param>
    /// <returns>简短基数标签。</returns>
    private static string FormatCardinality(CardinalityKind kind)
    {
        return kind switch
        {
            CardinalityKind.ZeroOrOne => "0..1",
            CardinalityKind.ExactlyOne => "1..1",
            CardinalityKind.OneOrMany => "1..*",
            _ => "0..*"
        };
    }

    /// <summary>中间 LDM 可以只存在于内存。每次从同一源对象得到相同标识，使下游 PDM 在改名后仍按血缘匹配。</summary>
    private static string LogicalId(string documentId, string role, string objectId)
    {
        byte[] key = System.Text.Encoding.UTF8.GetBytes($"Modelyx/LDM/{documentId.Length}:{documentId}/{role}/{objectId}");
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(key).AsSpan(0, 16));
    }
}
