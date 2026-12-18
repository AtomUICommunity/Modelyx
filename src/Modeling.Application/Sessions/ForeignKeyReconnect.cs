using Modeling.Application.Validation;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Sessions;

public sealed record ReferenceTarget(string Id, string Name, bool IsIndex, bool IsPrimary, IReadOnlyList<Column> Columns)
{
    public override string ToString() => $"{(IsIndex ? "唯一索引" : IsPrimary ? "主键" : "候选键")} {Name} ({string.Join(", ", Columns.Select(c => c.Code))})";
}

/// <summary>仅从原文档读取改接候选。确认时按稳定标识在工作副本上重新校验。</summary>
public sealed class ForeignKeyReconnect
{
    internal ModelDocument Snapshot { get; }
    internal string DiagramId { get; }
    internal string EdgeId { get; }
    internal bool MoveSource { get; }
    internal string DestinationId { get; }
    internal string ChildSymbolId { get; }
    internal string ParentSymbolId { get; }
    public ForeignKey Original { get; }
    public Table Child { get; }
    public Table Parent { get; }
    public IReadOnlyList<ReferenceTarget> Targets { get; }
    public ReferenceTarget? SuggestedTarget { get; }
    public IReadOnlyList<string> SuggestedChildren { get; } = [];

    public ForeignKeyReconnect(ModelDocument doc, string diagramId, string edgeId, bool moveSource, string destinationId)
    {
        Snapshot = doc;
        DiagramId = diagramId;
        EdgeId = edgeId;
        MoveSource = moveSource;
        DestinationId = destinationId;
        var sheet = doc.FindDiagram(diagramId) ?? throw new InvalidOperationException("图纸不存在。");
        var edge = sheet.ForeignKeySymbols.SingleOrDefault(e => e.Id == edgeId)
            ?? throw new InvalidOperationException("找不到原连线。");
        Original = doc.FindForeignKey(edge.ForeignKeyId) ?? throw new InvalidOperationException("找不到原外键。");
        TableSymbol Symbol(string id) => sheet.TableSymbols.SingleOrDefault(s => s.Id == id)
            ?? throw new InvalidOperationException("找不到表符号。");
        Table Resolve(string id) => doc.FindTable(id) ?? throw new InvalidOperationException("找不到关联表。");
        var source = Symbol(edge.SourceTableSymbolId);
        var target = Symbol(edge.TargetTableSymbolId);
        var destination = Symbol(destinationId);
        bool childFirst = source.TableId == Original.ChildTableId && target.TableId == Original.ParentTableId;
        if (!childFirst && (source.TableId != Original.ParentTableId || target.TableId != Original.ChildTableId))
            throw new InvalidOperationException("原连线与外键两端不一致，请先修复。");
        if (destination.TableId == (moveSource ? source : target).TableId)
            throw new InvalidOperationException("请拖到另一张表。");
        bool changeChild = childFirst == moveSource;
        ChildSymbolId = changeChild ? destination.Id : childFirst ? source.Id : target.Id;
        ParentSymbolId = changeChild ? childFirst ? target.Id : source.Id : destination.Id;
        Child = Resolve(Symbol(ChildSymbolId).TableId);
        Parent = Resolve(Symbol(ParentSymbolId).TableId);
        Targets = Keys(Parent).ToArray();

        var oldParent = Resolve(Original.ParentTableId);
        var oldChild = Resolve(Original.ChildTableId);
        var originalKeys = Keys(oldParent).Where(k => k.Id == (k.IsIndex ? Original.TargetIndexId : Original.TargetKeyId)).ToArray();
        if (originalKeys.Length != 1) return;
        var oldKey = originalKeys[0];
        if (Original.UnmappedReference || Original.ColumnPairs.Count != oldKey.Columns.Count ||
            !oldKey.Columns.Select(c => c.Id).SequenceEqual(Original.ColumnPairs.Select(p => p.ParentColumnId)) ||
            Original.ColumnPairs.Select(p => p.ChildColumnId).Distinct().Count() != Original.ColumnPairs.Count) return;

        var candidates = Targets.Where(k => k.IsIndex == oldKey.IsIndex && k.IsPrimary == oldKey.IsPrimary &&
            (changeChild ? k.Id == oldKey.Id :
                k.Columns.Count == oldKey.Columns.Count && k.Columns.Zip(oldKey.Columns, SameColumn).All(match => match))).ToArray();
        if (candidates.Length != 1) return;
        var key = candidates[0];
        List<string> children = [];
        for (int i = 0; i < key.Columns.Count; i++)
        {
            var previous = oldChild.FindColumn(Original.ColumnPairs[i].ChildColumnId);
            if (previous == null || !Compatible(oldKey.Columns[i], previous)) return;
            var matches = Child.Columns.Where(c => changeChild ? SameColumn(c, previous) : c.Id == previous.Id).ToArray();
            if (matches.Length != 1 || !CanMap(key.Columns[i], matches[0]) || children.Contains(matches[0].Id)) return;
            children.Add(matches[0].Id);
        }
        SuggestedTarget = key;
        SuggestedChildren = children;
    }

    private static IEnumerable<ReferenceTarget> Keys(Table table)
    {
        var keys = table.Keys.Where(k => !k.IsSourcePlaceholder)
            .Select(k => (k.Id, k.Name, Index: false, k.IsPrimary, Ids: k.ColumnIds))
            .Concat(table.Indexes.Where(i => i.IsUnique && !i.IsDisabled && !i.IsSourcePlaceholder &&
                string.IsNullOrWhiteSpace(i.FilterExpression))
                .Select(i => (i.Id, i.Name, Index: true, IsPrimary: false, Ids: i.Columns.Select(c => c.ColumnId).ToList())));
        foreach (var key in keys)
        {
            if (string.IsNullOrEmpty(key.Id) || key.Ids.Count == 0 || key.Ids.Distinct().Count() != key.Ids.Count) continue;
            var columns = key.Ids.Select(table.FindColumn).OfType<Column>().ToArray();
            if (columns.Length == key.Ids.Count)
                yield return new(key.Id, key.Name, key.Index, key.IsPrimary, columns);
        }
    }

    private bool SameColumn(Column a, Column b) => !string.IsNullOrWhiteSpace(a.Code) &&
        string.Equals(a.Code, b.Code, StringComparison.OrdinalIgnoreCase) && Compatible(a, b);

    private bool Compatible(Column parent, Column child)
    {
        var dialect = Snapshot.TargetDialect;
        string? PhysicalType(Column column) => string.IsNullOrWhiteSpace(column.DialectTypeOverride)
            ? column.Format(dialect) : column.DialectTypeOverride.Trim();
        return parent.LogicalType == child.LogicalType &&
            string.Equals(PhysicalType(parent), PhysicalType(child), StringComparison.OrdinalIgnoreCase) &&
            ModelValidator.HaveMatchingTypeParameters(parent, child, dialect);
    }

    public bool CanMap(Column parent, Column child) => Compatible(parent, child) &&
        (child.IsNullable || (Original.UpdateAction != ReferentialAction.SetNull && Original.DeleteAction != ReferentialAction.SetNull)) &&
        (child.IsNullable || !string.IsNullOrWhiteSpace(child.DefaultValue) ||
            (Original.UpdateAction != ReferentialAction.SetDefault && Original.DeleteAction != ReferentialAction.SetDefault));

    internal ForeignKey Build(string targetId, bool isIndex, IReadOnlyList<string> childIds)
    {
        var key = Targets.SingleOrDefault(k => k.Id == targetId && k.IsIndex == isIndex);
        if (key == null || childIds.Count != key.Columns.Count || childIds.Distinct().Count() != childIds.Count)
            throw new InvalidOperationException("请为目标键的每一列选择不同的子列。");
        string stem = $"FK_{Child.Code}_{Parent.Code}";
        string name = stem;
        for (int suffix = 2; Snapshot.ForeignKeys.Any(f => string.Equals(f.ConstraintName, name, StringComparison.OrdinalIgnoreCase)); suffix++)
            name = $"{stem}_{suffix}";
        var fk = new ForeignKey
        {
            ParentTableId = Parent.Id, ChildTableId = Child.Id, DisplayName = $"{Child.DisplayName}→{Parent.DisplayName}",
            ConstraintName = name, TargetKeyId = isIndex ? "" : key.Id, TargetIndexId = isIndex ? key.Id : null,
            UpdateAction = Original.UpdateAction, DeleteAction = Original.DeleteAction, PackageId = Original.PackageId
        };
        for (int i = 0; i < childIds.Count; i++)
        {
            if (Child.FindColumn(childIds[i]) is not { } child || !CanMap(key.Columns[i], child))
                throw new InvalidOperationException("请选择类型、尺寸和引用规则兼容的子列。");
            fk.ColumnPairs.Add(new() { ParentColumnId = key.Columns[i].Id, ChildColumnId = child.Id });
        }
        return fk;
    }
}

public sealed partial class DocumentSession
{
    public string ReconnectForeignKey(ForeignKeyReconnect plan, string targetId, bool isIndex,
        IReadOnlyList<string> childIds, bool deleteSharedNotes)
    {
        if (!ReferenceEquals(plan.Snapshot, Document))
            throw new InvalidOperationException("模型已变更，请取消并重新拖动。");
        string createdId = "";
        ExecuteEdit("改接外键", doc =>
        {
            var current = new ForeignKeyReconnect(doc, plan.DiagramId, plan.EdgeId, plan.MoveSource, plan.DestinationId);
            var fk = current.Build(targetId, isIndex, childIds);
            RemoveForeignKey(doc, current.Original.Id, deleteSharedNotes);
            doc.ForeignKeys.Add(fk);
            doc.FindDiagram(plan.DiagramId)!.ForeignKeySymbols.Add(new()
            {
                ForeignKeyId = fk.Id, SourceTableSymbolId = current.ChildSymbolId, TargetTableSymbolId = current.ParentSymbolId
            });
            createdId = fk.Id;
        });
        return createdId;
    }
}
