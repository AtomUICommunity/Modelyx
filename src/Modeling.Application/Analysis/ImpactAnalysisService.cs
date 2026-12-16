using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;

namespace Modeling.Application.Analysis;

/// <summary>
/// 跨模型血缘追溯与影响分析实现，追踪 CDM → LDM → PDM → OOM 正向派生链、外键/触发器/视图依赖、BPM 流程数据引用与跨图纸符号分布。
/// </summary>
public sealed class ImpactAnalysisService : IImpactAnalysisService
{
    /// <summary>
    /// 初始化影响分析服务实例。
    /// </summary>
    public ImpactAnalysisService()
    {
    }

    /// <summary>
    /// 为给定对象标识收集全部上游来源、下游派生及直接关联影响清单。
    /// </summary>
    /// <param name="document">多模型文档。</param>
    /// <param name="objectId">目标对象稳定标识。</param>
    /// <returns>按关系方向分类的受影响条目列表。</returns>
    public IReadOnlyList<ImpactAnalysisItem> Analyze(ModelDocument document, string objectId)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(objectId))
        {
            return [];
        }

        List<ImpactAnalysisItem> items = [];

        // 1. 若目标是 CDM DataItem：查找所有引用它的概念实体
        DataItem? dataItem = document.FindDataItem(objectId);
        if (dataItem is not null)
        {
            foreach (ConceptualEntity entity in document.ConceptualEntities)
            {
                if (entity.Attributes.Any(a => string.Equals(a.DataItemId, dataItem.Id, StringComparison.Ordinal)))
                {
                    items.Add(new ImpactAnalysisItem
                    {
                        Direction = "直接引用",
                        ModelLayer = "CDM",
                        ObjectId = entity.Id,
                        ObjectTitle = $"{entity.DisplayName} ({entity.Code})",
                        RelationDetail = $"概念实体属性绑定了数据项 {dataItem.DisplayName}"
                    });
                }
            }
        }

        // 2. 若目标是 CDM 实体：查找关系、继承及下游 LDM 派生实体
        ConceptualEntity? cdmEntity = document.FindConceptualEntity(objectId);
        if (cdmEntity is not null)
        {
            foreach (ConceptualRelationship rel in document.ConceptualRelationships.Where(r =>
                string.Equals(r.EntityOneId, cdmEntity.Id, StringComparison.Ordinal)
                || string.Equals(r.EntityTwoId, cdmEntity.Id, StringComparison.Ordinal)))
            {
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "直接引用",
                    ModelLayer = "CDM",
                    ObjectId = rel.Id,
                    ObjectTitle = rel.DisplayName,
                    RelationDetail = rel.IsManyToMany ? "参与概念 M:N 多对多关系" : "参与概念语义关系"
                });
            }

            foreach (LogicalEntity ldm in document.LogicalEntities.Where(le =>
                string.Equals(le.SourceObjectId, cdmEntity.Id, StringComparison.Ordinal)))
            {
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "下游派生",
                    ModelLayer = "LDM",
                    ObjectId = ldm.Id,
                    ObjectTitle = $"{ldm.DisplayName} ({ldm.Code})",
                    RelationDetail = "由该概念实体经 CDM → LDM 转换生成"
                });
            }
        }

        // 3. 若目标是 LDM 实体：查找上游 CDM 与下游 PDM 物理表
        LogicalEntity? ldmEntity = document.FindLogicalEntity(objectId);
        if (ldmEntity is not null)
        {
            if (!string.IsNullOrWhiteSpace(ldmEntity.SourceObjectId))
            {
                ConceptualEntity? sourceCdm = document.FindConceptualEntity(ldmEntity.SourceObjectId);
                if (sourceCdm is not null)
                {
                    items.Add(new ImpactAnalysisItem
                    {
                        Direction = "上游来源",
                        ModelLayer = "CDM",
                        ObjectId = sourceCdm.Id,
                        ObjectTitle = $"{sourceCdm.DisplayName} ({sourceCdm.Code})",
                        RelationDetail = "该逻辑实体派生自此概念实体"
                    });
                }
            }

            foreach (Table table in document.Tables.Where(t =>
                string.Equals(t.SourceObjectId, ldmEntity.Id, StringComparison.Ordinal)))
            {
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "下游派生",
                    ModelLayer = "PDM",
                    ObjectId = table.Id,
                    ObjectTitle = $"{table.DisplayName} ({table.GetQualifiedCode()})",
                    RelationDetail = "由该逻辑实体经 LDM → PDM 正向生成"
                });
            }
        }

        // 4. 若目标是 PDM 物理表：查找上游 LDM、外键、触发器、视图文本引用、BPM 节点引用及下游 OOM 类
        Table? physicalTable = document.FindTable(objectId);
        if (physicalTable is not null)
        {
            if (!string.IsNullOrWhiteSpace(physicalTable.SourceObjectId))
            {
                LogicalEntity? srcLdm = document.FindLogicalEntity(physicalTable.SourceObjectId);
                if (srcLdm is not null)
                {
                    items.Add(new ImpactAnalysisItem
                    {
                        Direction = "上游来源",
                        ModelLayer = "LDM",
                        ObjectId = srcLdm.Id,
                        ObjectTitle = $"{srcLdm.DisplayName} ({srcLdm.Code})",
                        RelationDetail = "物理表追溯源逻辑实体"
                    });
                }
            }

            foreach (ForeignKey fk in document.ForeignKeys.Where(f =>
                string.Equals(f.ParentTableId, physicalTable.Id, StringComparison.Ordinal)
                || string.Equals(f.ChildTableId, physicalTable.Id, StringComparison.Ordinal)))
            {
                string role = string.Equals(fk.ParentTableId, physicalTable.Id, StringComparison.Ordinal) ? "被子表引用（父表）" : "引用父表（子表）";
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "直接引用",
                    ModelLayer = "PDM",
                    ObjectId = fk.Id,
                    ObjectTitle = fk.ConstraintName,
                    RelationDetail = $"{role}：{fk.DisplayName}"
                });
            }

            foreach (DatabaseTrigger tr in document.Triggers.Where(t => string.Equals(t.TableId, physicalTable.Id, StringComparison.Ordinal)))
            {
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "直接引用",
                    ModelLayer = "PDM",
                    ObjectId = tr.Id,
                    ObjectTitle = tr.Name,
                    RelationDetail = $"表触发器（{tr.Timing} {tr.Event}）"
                });
            }

            foreach (DatabaseView view in document.Views.Where(v =>
                v.SqlQuery.Contains(physicalTable.Code, StringComparison.OrdinalIgnoreCase)))
            {
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "直接引用",
                    ModelLayer = "PDM",
                    ObjectId = view.Id,
                    ObjectTitle = $"{view.DisplayName} ({view.GetQualifiedCode()})",
                    RelationDetail = "视图查询 SQL 中引用了该物理表"
                });
            }

            foreach (OomClassifier cls in document.OomClassifiers.Where(c =>
                string.Equals(c.SourceObjectId, physicalTable.Id, StringComparison.Ordinal)))
            {
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "下游派生",
                    ModelLayer = "OOM",
                    ObjectId = cls.Id,
                    ObjectTitle = $"{cls.Namespace}.{cls.Name}",
                    RelationDetail = "由该物理表正向映射生成的 UML 领域类"
                });
            }
        }

        // 5. BPM 流程节点关联数据对象或流转上下游
        foreach (BpmNode node in document.BpmNodes.Where(n => string.Equals(n.RelatedDataObjectId, objectId, StringComparison.Ordinal)))
        {
            items.Add(new ImpactAnalysisItem
            {
                Direction = "流程关联",
                ModelLayer = "BPM",
                ObjectId = node.Id,
                ObjectTitle = node.Name,
                RelationDetail = $"业务流程节点（{node.Kind}）读写或依赖此数据对象"
            });
        }

        BpmNode? bpmNode = document.FindBpmNode(objectId);
        if (bpmNode is not null)
        {
            foreach (BpmFlow flow in document.BpmFlows.Where(f =>
                string.Equals(f.SourceNodeId, bpmNode.Id, StringComparison.Ordinal)
                || string.Equals(f.TargetNodeId, bpmNode.Id, StringComparison.Ordinal)))
            {
                bool isOutgoing = string.Equals(flow.SourceNodeId, bpmNode.Id, StringComparison.Ordinal);
                BpmNode? peer = document.FindBpmNode(isOutgoing ? flow.TargetNodeId : flow.SourceNodeId);
                items.Add(new ImpactAnalysisItem
                {
                    Direction = isOutgoing ? "下游流转" : "上游输入",
                    ModelLayer = "BPM",
                    ObjectId = peer?.Id ?? flow.Id,
                    ObjectTitle = peer?.Name ?? flow.Label,
                    RelationDetail = string.IsNullOrWhiteSpace(flow.Label) ? "流程控制流" : $"流转条件：{flow.Label}"
                });
            }
        }

        // 6. OOM 分类器上下游关系
        OomClassifier? oomClass = document.FindOomClassifier(objectId);
        if (oomClass is not null)
        {
            if (!string.IsNullOrWhiteSpace(oomClass.SourceObjectId))
            {
                Table? srcTable = document.FindTable(oomClass.SourceObjectId);
                if (srcTable is not null)
                {
                    items.Add(new ImpactAnalysisItem
                    {
                        Direction = "上游来源",
                        ModelLayer = "PDM",
                        ObjectId = srcTable.Id,
                        ObjectTitle = srcTable.GetQualifiedCode(),
                        RelationDetail = "UML 类追溯源物理表"
                    });
                }
            }

            foreach (OomRelationship rel in document.OomRelationships.Where(r =>
                string.Equals(r.SourceClassifierId, oomClass.Id, StringComparison.Ordinal)
                || string.Equals(r.TargetClassifierId, oomClass.Id, StringComparison.Ordinal)))
            {
                bool isSrc = string.Equals(rel.SourceClassifierId, oomClass.Id, StringComparison.Ordinal);
                OomClassifier? peer = document.FindOomClassifier(isSrc ? rel.TargetClassifierId : rel.SourceClassifierId);
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "直接引用",
                    ModelLayer = "OOM",
                    ObjectId = peer?.Id ?? rel.Id,
                    ObjectTitle = peer?.Name ?? rel.Name,
                    RelationDetail = $"UML {rel.Kind} 关系"
                });
            }
        }

        // 7. 跨图纸符号分布统计
        foreach (Diagram diagram in document.Diagrams)
        {
            int count = diagram.TableSymbols.Count(s => string.Equals(s.TableId, objectId, StringComparison.Ordinal))
                + diagram.NodeSymbols.Count(s => string.Equals(s.ModelObjectId, objectId, StringComparison.Ordinal));
            if (count > 0)
            {
                items.Add(new ImpactAnalysisItem
                {
                    Direction = "图纸符号",
                    ModelLayer = diagram.Kind.ToString(),
                    ObjectId = diagram.Id,
                    ObjectTitle = diagram.Name,
                    RelationDetail = $"在该图纸中呈现 {count} 个可视化符号"
                });
            }
        }

        return items;
    }
}
