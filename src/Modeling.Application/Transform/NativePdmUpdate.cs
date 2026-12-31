using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Application.Transform;

/// <summary>原生模型对象 ID 与生成器的来源 ID 不同。仅合并明确匹配的定义，保留目标独有对象。</summary>
public static class NativePdmUpdate
{
    public static ModelDocument Build(ModelDocument previous, ModelDocument generated, PhysicalAuditColumnOptions audit,
        Func<Column, string> physicalType)
    {
        var proposal = previous.Clone();
        var comparer = previous.TargetDialect == Modeling.Domain.Shared.DatabaseDialectKind.PostgreSql
            ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var tables = new Dictionary<string, Table>();
        var columns = new Dictionary<string, string>();
        var keys = new Dictionary<string, string>();
        var references = new Dictionary<string, string>();
        foreach (var source in generated.Tables)
        {
            var matches = proposal.Tables.Where(t => comparer.Equals(t.Schema, source.Schema) && comparer.Equals(t.Code, source.Code)).ToList();
            if (matches.Count > 1 || source.Columns.GroupBy(c => c.Code, comparer).Any(g => g.Count() > 1))
                throw new InvalidOperationException($"表 {source.Code} 或列代码重复，无法安全匹配。");
            var table = matches.SingleOrDefault();
            if (table == null)
            {
                table = source.Clone();
                table.Indexes.Clear();
                table.Keys.Clear();
                proposal.Tables.Add(table);
            }
            tables.Add(source.Id, table);
            table.DisplayName = source.DisplayName;
            if (!string.IsNullOrWhiteSpace(source.Comment)) table.Comment = source.Comment;
            foreach (var item in source.Columns)
            {
                var column = table.Columns.SingleOrDefault(c => comparer.Equals(c.Code, item.Code));
                if (column == null)
                {
                    column = item.Clone();
                    table.Columns.Add(column);
                }
                columns.Add(item.Id, column.Id);
                column.DisplayName = item.DisplayName;
                if (!string.IsNullOrWhiteSpace(item.Comment)) column.Comment = item.Comment;
                if (column.ComputedExpression != null || column.DomainId != null) continue;
                // 原生 PDM 常缺少 CDM 子类型标记。以目标库实际声明为准，避免只因标记不同修改整表。
                if (string.IsNullOrWhiteSpace(column.DialectTypeOverride) && item.ConceptualType != "<UNDEF>" &&
                    !string.Equals(physicalType(column), physicalType(item), StringComparison.OrdinalIgnoreCase))
                {
                    column.LogicalType = item.LogicalType;
                    column.Length = item.Length;
                    column.Precision = item.Precision;
                    column.Scale = item.Scale;
                    column.PreferNumeric = item.PreferNumeric;
                    column.ConceptualType = item.ConceptualType;
                }
                column.IsIdentity |= item.IsIdentity;
                // 同名原生列只接收上游明确指定的默认值，不清除目标独有配置。
                if (!column.IsIdentity && !string.IsNullOrWhiteSpace(item.DefaultValue))
                    column.DefaultValue = item.DefaultValue;
                column.IsNullable = item.IsNullable && !column.IsIdentity && table.GetPrimaryKey()?.ColumnIds.Contains(column.Id) != true;
            }
            foreach (var item in source.Keys)
            {
                var ids = item.ColumnIds.Select(id => columns[id]).ToList();
                var key = table.Keys.FirstOrDefault(k => k.ColumnIds.SequenceEqual(ids));
                if (key == null)
                {
                    if ((item.IsPrimary && table.GetPrimaryKey() != null) || table.Keys.Any(k => comparer.Equals(k.Name, item.Name))) continue;
                    key = item.Clone();
                    key.ColumnIds = ids;
                    table.Keys.Add(key);
                }
                keys[item.Id] = key.Id;
            }
            audit.ApplyTo(table, previous.TargetDialect);
        }

        foreach (var item in generated.ForeignKeys)
        {
            if (!keys.TryGetValue(item.TargetKeyId, out var keyId)) continue;
            var fk = item.Clone();
            fk.ParentTableId = tables[item.ParentTableId].Id;
            fk.ChildTableId = tables[item.ChildTableId].Id;
            fk.TargetKeyId = keyId;
            foreach (var pair in fk.ColumnPairs)
            {
                pair.ParentColumnId = columns[pair.ParentColumnId];
                pair.ChildColumnId = columns[pair.ChildColumnId];
            }
            var existing = proposal.ForeignKeys.FirstOrDefault(f => f.ChildTableId == fk.ChildTableId &&
                f.ParentTableId == fk.ParentTableId && f.ColumnPairs.Select(p => (p.ChildColumnId, p.ParentColumnId))
                    .SequenceEqual(fk.ColumnPairs.Select(p => (p.ChildColumnId, p.ParentColumnId))));
            if (existing == null)
            {
                if (proposal.ForeignKeys.Any(f => comparer.Equals(f.ConstraintName, fk.ConstraintName))) continue;
                proposal.ForeignKeys.Add(fk);
            }
            references[item.Id] = existing?.Id ?? fk.Id;
        }

        foreach (var source in generated.Tables)
        foreach (var item in source.Indexes)
        {
            var table = tables[source.Id];
            var index = item.Clone();
            foreach (var column in index.Columns) column.ColumnId = columns[column.ColumnId];
            if (table.Indexes.Any(i => comparer.Equals(i.Name, index.Name) ||
                i.Columns.Select(c => c.ColumnId).SequenceEqual(index.Columns.Select(c => c.ColumnId)))) continue;
            if (index.GeneratedForForeignKeyId is { } id) index.GeneratedForForeignKeyId = references.GetValueOrDefault(id);
            table.Indexes.Add(index);
        }
        PhysicalDiagramProjection.Merge(proposal, generated, tables);
        return proposal;
    }
}
