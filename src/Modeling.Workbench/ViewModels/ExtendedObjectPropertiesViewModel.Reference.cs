using Modeling.Application.Validation;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

public sealed partial class ExtendedObjectPropertiesViewModel
{
    private readonly List<string> _parentJoinColumns = [];
    private static readonly ModelPropertyChoice[] Actions =
    [
        new("NoAction", "无动作（NO ACTION）"), new("Cascade", "级联（CASCADE）"), new("Restrict", "限制（RESTRICT）"),
        new("SetNull", "设为空（SET NULL）"), new("SetDefault", "设为默认值（SET DEFAULT）")
    ];

    /// <summary>外键的父表和目标键确定父列，允许在同一组父列上重配子列；无目标键的旧引用仍可查看。</summary>
    private void LoadReference(ModelDocument doc, ForeignKey fk)
    {
        var parent = doc.FindTable(fk.ParentTableId);
        var child = doc.FindTable(fk.ChildTableId);
        var key = parent?.Keys.FirstOrDefault(k => k.Id == fk.TargetKeyId);
        var index = parent?.Indexes.FirstOrDefault(i => i.Id == fk.TargetIndexId && i.IsUnique);
        var targetColumns = key?.ColumnIds ?? index?.Columns.Select(c => c.ColumnId).ToList();
        Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("引用"), fk.ConstraintName);
        RelationEndpoints = $"父表　{parent?.GetQualifiedCode() ?? fk.ParentTableId}　　子表　{child?.GetQualifiedCode() ?? fk.ChildTableId}　　父键　{key?.Name ?? index?.Name ?? fk.TargetKeyId}";
        Add("DisplayName", "名称", fk.DisplayName); Add("ConstraintName", "约束代码", fk.ConstraintName);
        Add("ChildCardinality", "子端基数（空值自动推导）", fk.ChildCardinality);
        Add("UpdateAction", "更新规则", fk.UpdateAction.ToString(), choices: Actions);
        Add("DeleteAction", "删除规则", fk.DeleteAction.ToString(), choices: Actions);
        Add("Comment", "注释", fk.Comment, true);
        _parentJoinColumns.Clear();
        if (parent == null || child == null || targetColumns is not { Count: > 0 } || targetColumns.Any(id => parent.FindColumn(id) == null))
        {
            if (fk.ColumnPairs.Count > 0)
                RelationEndpoints += "\n" + string.Join("，", fk.ColumnPairs.Select(p => $"{parent?.FindColumn(p.ParentColumnId)?.Code ?? p.ParentColumnId} → {child?.FindColumn(p.ChildColumnId)?.Code ?? p.ChildColumnId}"));
            return;
        }
        // SQL Anywhere 支持复合父键列重排；没有修改映射时对任何方言都保留原连接清单。
        var existing = fk.ColumnPairs.Select(p => p.ParentColumnId).ToArray();
        bool keepOrder = doc.TargetDialect == DatabaseDialectKind.SqlAnywhere && existing.Length == targetColumns.Count
            && existing.ToHashSet(StringComparer.Ordinal).SetEquals(targetColumns);
        _parentJoinColumns.AddRange(keepOrder ? existing : targetColumns);
        for (int i = 0; i < _parentJoinColumns.Count; i++)
        {
            var parentId = _parentJoinColumns[i];
            var selectedColumn = fk.ColumnPairs.FirstOrDefault(p => p.ParentColumnId == parentId)?.ChildColumnId;
            var choices = new List<ModelPropertyChoice> { new(null, "（请选择子列）") };
            choices.AddRange(child.Columns.Select(c => new ModelPropertyChoice(c.Id, $"{c.Code}（{c.DisplayName}）")));
            Add("ChildColumn" + i, parent.FindColumn(parentId)!.Code + " → 子列", selectedColumn, choices: choices);
        }
    }

    private bool MappingChanged => Fields.Any(f => f.Key.StartsWith("ChildColumn", StringComparison.Ordinal) && f.IsChanged);

    private string? ValidateReference(ModelDocument doc, ForeignKey fk)
    {
        var child = doc.FindTable(fk.ChildTableId);
        if (FindField("ChildCardinality").IsChanged && Ref("ChildCardinality") is { } value && ErCardinality.Parse(value) == null)
            return "子端基数无效。可填写 0..1、1..1、0..*、1..* 或范围组合。";
        if (FindField("ConstraintName").IsChanged && doc.ForeignKeys.Any(r => r.Id != fk.Id && r.ChildTableId == fk.ChildTableId &&
            string.Equals(r.ConstraintName, Text("ConstraintName"), StringComparison.OrdinalIgnoreCase)))
            return "子表已存在同代码的外键约束。";
        bool changed = MappingChanged;
        if (!changed && !FindField("DeleteAction").IsChanged && !FindField("UpdateAction").IsChanged) return null;
        var parent = doc.FindTable(fk.ParentTableId);
        var pairs = changed ? DraftPairs() : fk.ColumnPairs;
        if (changed && pairs.Select(p => p.ChildColumnId).Distinct(StringComparer.Ordinal).Count() != pairs.Count)
            return "复合外键的每组连接必须选择不同的子列。";
        var needsNull = Selected<ReferentialAction>("DeleteAction") == ReferentialAction.SetNull || Selected<ReferentialAction>("UpdateAction") == ReferentialAction.SetNull;
        foreach (var pair in pairs)
        {
            var childColumn = child?.FindColumn(pair.ChildColumnId);
            if (changed)
            {
                var parentColumn = parent?.FindColumn(pair.ParentColumnId);
                if (parentColumn == null || childColumn == null) return "请为目标键的每一列选择有效子列。";
                if (parentColumn.LogicalType != childColumn.LogicalType || !ModelValidator.HaveMatchingTypeParameters(parentColumn, childColumn, doc.TargetDialect))
                    return $"父列“{parentColumn.Code}”和子列“{childColumn.Code}”的数据类型或尺寸不匹配。";
            }
            if (needsNull && childColumn is { IsNullable: false }) return $"子列“{childColumn.Code}”不允许为空，无法采用 SET NULL。";
        }
        return null;
    }

    private List<ForeignKeyColumnPair> DraftPairs() => _parentJoinColumns.Select((parent, i) =>
        new ForeignKeyColumnPair { ParentColumnId = parent, ChildColumnId = Text("ChildColumn" + i) }).ToList();

    private void UpdateReference(ForeignKey fk)
    {
        fk.DisplayName = Edited("DisplayName", fk.DisplayName);
        fk.ConstraintName = Edited("ConstraintName", fk.ConstraintName);
        fk.UpdateAction = Selected<ReferentialAction>("UpdateAction");
        fk.DeleteAction = Selected<ReferentialAction>("DeleteAction");
        if (FindField("ChildCardinality").IsChanged) fk.ChildCardinality = Ref("ChildCardinality");
        fk.Comment = Edited("Comment", fk.Comment, false);
        if (MappingChanged) fk.ColumnPairs = DraftPairs();
    }
}
