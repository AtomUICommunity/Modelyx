using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Transform;

/// <summary>
/// 物理数据模型（PDM）向面向对象模型（OOM / UML 类图）的正向转换器，支持实体类生成、外键导航关系映射与源表溯源。
/// </summary>
public sealed class PhysicalToOomTransformer : IPhysicalToOomTransformer
{
    /// <summary>
    /// 初始化 PDM 到 OOM 转换器实例。
    /// </summary>
    public PhysicalToOomTransformer()
    {
    }

    /// <summary>
    /// 将文档中的全部物理表和外键同步为 OOM UML 分类器、关联关系及 UML 类图布局。
    /// </summary>
    /// <param name="document">源文档。</param>
    /// <returns>更新后的文档深拷贝。</returns>
    public ModelDocument Transform(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        ModelDocument target = document.Clone();
        if (target.Tables.Count == 0)
        {
            return target;
        }

        Dictionary<string, OomClassifier> tableToClassMap = new(StringComparer.Ordinal);

        foreach (Table table in target.Tables)
        {
            OomClassifier? existing = target.OomClassifiers.FirstOrDefault(c =>
                string.Equals(c.SourceObjectId, table.Id, StringComparison.Ordinal));

            OomClassifier cls = existing ?? new OomClassifier
            {
                Id = Guid.NewGuid().ToString("N"),
                SourceObjectId = table.Id,
                Namespace = "Enterprise.Domain.Entities",
                Kind = OomClassifierKind.Class
            };

            cls.DisplayName = table.DisplayName;
            // 若已有手工命名的同源 UML 类则保留其类名，仅对新建类自动推导单数类名
            if (existing is null || string.IsNullOrWhiteSpace(cls.Name))
            {
                cls.Name = ToSingularClassName(table.Code);
            }
            cls.Comment = string.IsNullOrWhiteSpace(table.Comment) ? $"映射自物理表 {table.GetQualifiedCode()}" : table.Comment;
            cls.Attributes = table.Columns.Select(col => new OomAttribute
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = col.Code,
                DataType = MapLogicalTypeToCodeType(col.LogicalType, col.IsNullable),
                Visibility = OomVisibility.Public,
                DefaultValue = col.DefaultValue,
                Comment = string.IsNullOrWhiteSpace(col.Comment) ? col.DisplayName : col.Comment
            }).ToList();

            if (cls.Operations.Count == 0)
            {
                cls.Operations.Add(new OomOperation
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = "Validate",
                    ReturnType = "bool",
                    Visibility = OomVisibility.Public,
                    Comment = "校验领域实体完整性规则"
                });
            }

            if (existing is null)
            {
                target.OomClassifiers.Add(cls);
            }

            tableToClassMap[table.Id] = cls;
        }

        foreach (ForeignKey fk in target.ForeignKeys)
        {
            if (!tableToClassMap.TryGetValue(fk.ChildTableId, out OomClassifier? childClass)
                || !tableToClassMap.TryGetValue(fk.ParentTableId, out OomClassifier? parentClass))
            {
                continue;
            }

            OomRelationKind relKind = fk.DeleteAction == ReferentialAction.Cascade
                ? OomRelationKind.Composition
                : OomRelationKind.Association;

            if (!target.OomRelationships.Any(r =>
                string.Equals(r.SourceClassifierId, childClass.Id, StringComparison.Ordinal)
                && string.Equals(r.TargetClassifierId, parentClass.Id, StringComparison.Ordinal)
                && string.Equals(r.Name, fk.ConstraintName, StringComparison.Ordinal)))
            {
                target.OomRelationships.Add(new OomRelationship
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = fk.ConstraintName,
                    SourceClassifierId = childClass.Id,
                    TargetClassifierId = parentClass.Id,
                    Kind = relKind,
                    SourceMultiplicity = "0..*",
                    TargetMultiplicity = "1"
                });
            }
        }

        // 生成或更新 UML 类图
        Diagram? umlDiagram = target.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.UmlClass);
        if (umlDiagram is null)
        {
            umlDiagram = new Diagram
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "OOM · 领域模型 UML 类图",
                Kind = DiagramKind.UmlClass,
                Description = "由物理数据模型映射生成的面向对象 UML 类图"
            };
            target.Diagrams.Add(umlDiagram);
        }

        int index = 0;
        foreach (OomClassifier cls in tableToClassMap.Values)
        {
            if (!umlDiagram.NodeSymbols.Any(n => string.Equals(n.ModelObjectId, cls.Id, StringComparison.Ordinal)))
            {
                umlDiagram.NodeSymbols.Add(new DiagramNodeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelObjectId = cls.Id,
                    Kind = DiagramSymbolKind.UmlClassifier,
                    X = 64 + (index % 3) * 316,
                    Y = 64 + (index / 3) * 260,
                    Width = 264,
                    Height = Math.Max(156, 76 + (cls.Attributes.Count + cls.Operations.Count) * 21),
                    AccentColor = "#2F54EB"
                });
            }

            index++;
        }

        foreach (OomRelationship rel in target.OomRelationships)
        {
            DiagramNodeSymbol? srcSym = umlDiagram.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, rel.SourceClassifierId, StringComparison.Ordinal));
            DiagramNodeSymbol? tgtSym = umlDiagram.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, rel.TargetClassifierId, StringComparison.Ordinal));
            if (srcSym is not null && tgtSym is not null
                && !umlDiagram.EdgeSymbols.Any(e => string.Equals(e.ModelRelationId, rel.Id, StringComparison.Ordinal)))
            {
                umlDiagram.EdgeSymbols.Add(new DiagramEdgeSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ModelRelationId = rel.Id,
                    SourceNodeSymbolId = srcSym.Id,
                    TargetNodeSymbolId = tgtSym.Id,
                    StyleKind = $"Uml{rel.Kind}",
                    Label = rel.Name,
                    SourceCardinality = rel.SourceMultiplicity,
                    TargetCardinality = rel.TargetMultiplicity
                });
            }
        }

        return target;
    }

    /// <summary>
    /// 将逻辑数据类型映射为通用面向对象类型名称（默认 C# 风格，代码生成器会按目标语言再次映射）。
    /// </summary>
    /// <param name="logicalType">逻辑类型。</param>
    /// <param name="isNullable">是否可空。</param>
    /// <returns>类型名称。</returns>
    private static string MapLogicalTypeToCodeType(LogicalDataType logicalType, bool isNullable)
    {
        string baseType = logicalType switch
        {
            LogicalDataType.Integer => "int",
            LogicalDataType.BigInteger => "long",
            LogicalDataType.SmallInteger => "short",
            LogicalDataType.Decimal => "decimal",
            LogicalDataType.Double => "double",
            LogicalDataType.Boolean => "bool",
            LogicalDataType.Date => "DateOnly",
            LogicalDataType.DateTime => "DateTime",
            LogicalDataType.Timestamp => "DateTimeOffset",
            LogicalDataType.Guid => "Guid",
            LogicalDataType.Binary => "byte[]",
            _ => "string"
        };

        return isNullable ? $"{baseType}?" : baseType;
    }

    /// <summary>
    /// 将常见英文复数表名平滑规整为单数领域类名。
    /// </summary>
    /// <param name="tableCode">表标识符。</param>
    /// <returns>规范类名。</returns>
    private static string ToSingularClassName(string tableCode)
    {
        if (string.IsNullOrWhiteSpace(tableCode))
        {
            return "Entity";
        }

        if (tableCode.EndsWith("ies", StringComparison.OrdinalIgnoreCase) && tableCode.Length > 3)
        {
            return tableCode[..^3] + "y";
        }

        if (tableCode.EndsWith('s') && !tableCode.EndsWith("ss", StringComparison.OrdinalIgnoreCase) && tableCode.Length > 2)
        {
            return tableCode[..^1];
        }

        return tableCode;
    }
}
