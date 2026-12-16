using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

namespace Modeling.Domain.Diagrams;

/// <summary>将数据模型的两端基数按图符实例方向投影，画布、打印及矢量导出共用。</summary>
public static class ErCardinality
{
    /// <summary>返回概念或逻辑关系靠近起点、终点的基数；其它语义连线返回空。</summary>
    public static (CardinalityKind Source, CardinalityKind Target)? Resolve(ModelDocument model, Diagram diagram, DiagramEdgeSymbol edge)
    {
        var from = diagram.NodeSymbols.FirstOrDefault(n => n.Id == edge.SourceNodeSymbolId)?.ModelObjectId;
        var to = diagram.NodeSymbols.FirstOrDefault(n => n.Id == edge.TargetNodeSymbolId)?.ModelObjectId;
        if (diagram.Kind == DiagramKind.ConceptualEr && model.ConceptualRelationships.FirstOrDefault(r => r.Id == edge.ModelRelationId) is { } cdm)
            return Orient(from, to, cdm.EntityOneId, cdm.EntityTwoId, cdm.TwoToOneCardinality, cdm.OneToTwoCardinality);
        if (diagram.Kind == DiagramKind.LogicalEr && model.LogicalRelationships.FirstOrDefault(r => r.Id == edge.ModelRelationId) is { } ldm)
        {
            if (from == ldm.ChildEntityId && to == from && ldm.ParentEntityId == from && edge.LogicalSourceIsParent)
                return (ldm.ParentCardinality, ldm.ChildCardinality);
            return Orient(from, to, ldm.ChildEntityId, ldm.ParentEntityId, ldm.ChildCardinality, ldm.ParentCardinality);
        }
        return null;
    }

    /// <summary>根据子表外键列的可空性与唯一约束推导关系，再按实际图符的两端排序。</summary>
    public static (CardinalityKind Source, CardinalityKind Target)? Resolve(ModelDocument model, Diagram diagram, ForeignKeySymbol symbol)
    {
        var fk = model.FindForeignKey(symbol.ForeignKeyId);
        if (fk == null || model.FindTable(fk.ChildTableId) is not { } child) return null;
        var columns = fk.ColumnPairs.Select(p => p.ChildColumnId).ToHashSet(StringComparer.Ordinal);
        bool mandatory = columns.Count > 0 && columns.All(c => child.FindColumn(c)?.IsNullable == false);
        bool unique = child.Keys.Any(k => k.ColumnIds.Count > 0 && k.ColumnIds.All(columns.Contains)) ||
            child.Indexes.Any(i => i.IsUnique && !i.IsDisabled && string.IsNullOrWhiteSpace(i.FilterExpression) && i.Columns.Count > 0 &&
                i.Columns.All(c => columns.Contains(c.ColumnId)));
        var from = diagram.TableSymbols.FirstOrDefault(s => s.Id == symbol.SourceTableSymbolId)?.TableId;
        var to = diagram.TableSymbols.FirstOrDefault(s => s.Id == symbol.TargetTableSymbolId)?.TableId;
        var childCardinality = Parse(fk.ChildCardinality) ?? (unique ? CardinalityKind.ZeroOrOne : CardinalityKind.ZeroOrMany);
        return Orient(from, to, fk.ChildTableId, fk.ParentTableId, childCardinality,
            mandatory ? CardinalityKind.ExactlyOne : CardinalityKind.ZeroOrOne);
    }

    /// <summary>读取 的基数写法，包括星号与 n 的多端记号；未指定或无法识别时返回空。</summary>
    public static CardinalityKind? Parse(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "1" or "1,1" or "1..1" or "exactlyone" => CardinalityKind.ExactlyOne,
        "0,1" or "0..1" or "zeroorone" => CardinalityKind.ZeroOrOne,
        "1,n" or "1,*" or "1..n" or "1..*" or "oneormany" => CardinalityKind.OneOrMany,
        "*" or "n" or "0,n" or "0,*" or "0..n" or "0..*" or "zeroormany" => CardinalityKind.ZeroOrMany,
        _ => ParseRanges(value)
    };

    /// <summary>把 PDM 允许的自定义子端约束（如 2..n、10 或 1..2,4..n）映射为零/一/多端点。具体上下限仍由物理引用保存。</summary>
    private static CardinalityKind? ParseRanges(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        int minimum = int.MaxValue, maximum = 0;
        foreach (string range in value.Split(','))
        {
            string[] limits = range.Split("..", StringSplitOptions.TrimEntries);
            if (limits.Length > 2 || !int.TryParse(limits[0], out int lower) || lower < 0) return null;
            string upperText = limits[^1];
            int upper = int.MaxValue;
            if (!upperText.Equals("n", StringComparison.OrdinalIgnoreCase) && upperText != "*" &&
                (!int.TryParse(upperText, out upper) || upper < lower)) return null;
            minimum = Math.Min(lower, minimum);
            maximum = Math.Max(upper, maximum);
        }
        return (minimum == 0, maximum > 1) switch
        {
            (true, true) => CardinalityKind.ZeroOrMany,
            (false, true) => CardinalityKind.OneOrMany,
            (true, false) => CardinalityKind.ZeroOrOne,
            _ => CardinalityKind.ExactlyOne
        };
    }

    /// <summary>符号反向时交换两端；引用不属于该关系时避免显示错误的端点。</summary>
    private static (CardinalityKind Source, CardinalityKind Target)? Orient(string? from, string? to, string first, string second,
        CardinalityKind atFirst, CardinalityKind atSecond)
    {
        if (from == first && to == second) return (atFirst, atSecond);
        return from == second && to == first ? (atSecond, atFirst) : null;
    }
}
