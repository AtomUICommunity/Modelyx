using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.Physical;

namespace Modeling.Application.Transform;

/// <summary>
/// 物理模型到逻辑模型与概念模型的双向反向同步服务实现（PDM → LDM → CDM），支持增量更新已有实体属性与血缘追溯。
/// </summary>
public sealed class PhysicalToLogicalReverseSyncService : IPhysicalToLogicalReverseSyncService
{
    /// <summary>初始化反向同步服务实例。</summary>
    public PhysicalToLogicalReverseSyncService()
    {
    }

    /// <summary>
    /// 遍历文档中的全部物理表，将其最新列结构反向同步回 LDM 逻辑实体与 CDM 概念实体，并同步补全缺失图纸符号。
    /// </summary>
    /// <param name="document">多模型文档工作副本。</param>
    /// <returns>可读的反向同步统计摘要。</returns>
    public string ReverseSyncPhysicalToLogicalAndConceptual(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        int ldmUpdated = 0;
        int ldmCreated = 0;
        int cdmCreated = 0;

        Diagram? ldmDiagram = document.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.LogicalEr);
        Diagram? cdmDiagram = document.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.ConceptualEr);

        foreach (Table table in document.Tables)
        {
            // 1. 查找已有映射的 LDM 逻辑实体（按 SourceObjectId 或 Code）
            LogicalEntity? ldm = !string.IsNullOrWhiteSpace(table.SourceObjectId)
                ? document.FindLogicalEntity(table.SourceObjectId)
                : document.LogicalEntities.FirstOrDefault(e => string.Equals(e.Code, table.Code, StringComparison.OrdinalIgnoreCase));

            if (ldm is null)
            {
                ldm = new LogicalEntity
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = table.DisplayName,
                    Code = table.Code,
                    Comment = table.Comment,
                    SourceObjectId = table.Id
                };
                document.LogicalEntities.Add(ldm);
                table.SourceObjectId = ldm.Id;
                ldmCreated++;

                if (ldmDiagram is not null && !ldmDiagram.NodeSymbols.Any(n => string.Equals(n.ModelObjectId, ldm.Id, StringComparison.Ordinal)))
                {
                    int idx = ldmDiagram.NodeSymbols.Count;
                    ldmDiagram.NodeSymbols.Add(new DiagramNodeSymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ModelObjectId = ldm.Id,
                        Kind = DiagramSymbolKind.LogicalEntity,
                        X = 72 + (idx % 3) * 300,
                        Y = 80 + (idx / 3) * 210,
                        Width = 248,
                        Height = 148,
                        AccentColor = "#722ED1"
                    });
                }
            }
            else
            {
                ldm.DisplayName = table.DisplayName;
                ldm.Code = table.Code;
                ldm.Comment = table.Comment;
                ldmUpdated++;
            }

            // 同步列到逻辑实体属性（保留原有稳定 ID）
            foreach (Column col in table.Columns)
            {
                LogicalAttribute? attr = ldm.Attributes.FirstOrDefault(a =>
                    string.Equals(a.Code, col.Code, StringComparison.OrdinalIgnoreCase));
                if (attr is null)
                {
                    ldm.Attributes.Add(new LogicalAttribute
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        DisplayName = col.DisplayName,
                        Code = col.Code,
                        LogicalType = col.LogicalType,
                        Length = col.Length,
                        Precision = col.Precision,
                        Scale = col.Scale,
                        DefaultValue = col.DefaultValue,
                        IsMandatory = !col.IsNullable
                    });
                }
                else
                {
                    attr.DisplayName = col.DisplayName;
                    attr.LogicalType = col.LogicalType;
                    attr.Length = col.Length;
                    attr.Precision = col.Precision;
                    attr.Scale = col.Scale;
                    attr.DefaultValue = col.DefaultValue;
                    attr.IsMandatory = !col.IsNullable;
                }
            }

            // 2. 反向确保 CDM 概念实体与共享 DataItem 存在
            ConceptualEntity? cdm = document.ConceptualEntities.FirstOrDefault(e =>
                string.Equals(e.Code, table.Code, StringComparison.OrdinalIgnoreCase));
            if (cdm is null)
            {
                cdm = new ConceptualEntity
                {
                    Id = Guid.NewGuid().ToString("N"),
                    DisplayName = table.DisplayName,
                    Code = table.Code,
                    Comment = table.Comment
                };

                foreach (Column col in table.Columns)
                {
                    DataItem? di = document.DataItems.FirstOrDefault(d => string.Equals(d.Code, col.Code, StringComparison.OrdinalIgnoreCase));
                    if (di is null)
                    {
                        di = new DataItem
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            DisplayName = col.DisplayName,
                            Code = col.Code,
                            LogicalType = col.LogicalType,
                            Length = col.Length,
                            Precision = col.Precision,
                            Scale = col.Scale,
                            DefaultValue = col.DefaultValue
                        };
                        document.DataItems.Add(di);
                    }

                    cdm.Attributes.Add(new ConceptualAttribute
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        DataItemId = di.Id,
                        IsMandatory = !col.IsNullable,
                        IsPrimaryIdentifier = table.IsPrimaryKeyColumn(col.Id)
                    });
                }

                document.ConceptualEntities.Add(cdm);
                cdmCreated++;

                if (cdmDiagram is not null && !cdmDiagram.NodeSymbols.Any(n => string.Equals(n.ModelObjectId, cdm.Id, StringComparison.Ordinal)))
                {
                    int idx = cdmDiagram.NodeSymbols.Count;
                    cdmDiagram.NodeSymbols.Add(new DiagramNodeSymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ModelObjectId = cdm.Id,
                        Kind = DiagramSymbolKind.ConceptualEntity,
                        X = 72 + (idx % 3) * 300,
                        Y = 80 + (idx / 3) * 210,
                        Width = 248,
                        Height = 148,
                        AccentColor = "#08979C"
                    });
                }
            }
        }

        return $"双向反向同步完成：LDM 更新 {ldmUpdated} 个、新建 {ldmCreated} 个；CDM 补充 {cdmCreated} 个概念实体与共享 DataItem。";
    }
}
