using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Sessions;

/// <summary>在一个模型快照中切换物理数据库，保留显式所有者、版本和数据库专属列类型。</summary>
public static class PhysicalDatabaseTarget
{
    /// <summary>迁移隐式表架构并恢复目标方言的类型覆盖；同名表在目标数据库中会冲突时终止本次切换。</summary>
    public static void Change(ModelDocument document, DatabaseDialectKind target, string? version = null)
    {
        var source = document.TargetDialect;
        if (source == target)
        {
            if (version is not null) document.TargetDialectVersion = version;
            return;
        }

        string previousSchema = DatabaseDialectDefaults.Schema(source);
        string targetSchema = DatabaseDialectDefaults.Schema(target);
        var oldNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in document.Tables)
        {
            bool followsDefault = table.UsesDefaultSchema ?? string.Equals(table.Schema, previousSchema, StringComparison.OrdinalIgnoreCase);
            string schema = followsDefault ? targetSchema : table.Schema;
            string qualified = target == DatabaseDialectKind.Sqlite || string.IsNullOrWhiteSpace(schema) ? table.Code : schema + "." + table.Code;
            string original = table.GetQualifiedCode();
            if (oldNames.TryGetValue(qualified, out var other) && !string.Equals(original, other, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"无法切换到 {target}：表 {other} 与 {original} 在此数据库中重名（{qualified}）。请先调整表名或所有者。");
            oldNames[qualified] = original;
        }

        foreach (var table in document.Tables)
        {
            table.UsesDefaultSchema ??= string.Equals(table.Schema, previousSchema, StringComparison.OrdinalIgnoreCase);
            if (table.UsesDefaultSchema == true) table.Schema = targetSchema;
            foreach (var column in table.Columns)
            {
                if (string.IsNullOrWhiteSpace(column.DialectTypeOverride)) column.DialectTypeOverrides.Remove(source);
                else column.DialectTypeOverrides[source] = column.DialectTypeOverride;
                column.DialectTypeOverride = column.DialectTypeOverrides.GetValueOrDefault(target);
            }
        }

        // 用户定义的同名所有者仍有表、视图、序列等对象时，不能删除该架构。
        var owners = document.Tables.Select(t => t.Schema).Concat(document.Views.Select(v => v.Schema))
            .Concat(document.StoredProcedures.Select(p => p.Schema)).Concat(document.Sequences.Select(s => s.Schema))
            .Concat(document.Synonyms.Select(s => s.Schema));
        if (!owners.Contains(previousSchema, StringComparer.OrdinalIgnoreCase))
            document.Schemas.RemoveAll(s => string.Equals(s, previousSchema, StringComparison.OrdinalIgnoreCase));
        if (targetSchema.Length > 0 && !document.Schemas.Contains(targetSchema, StringComparer.OrdinalIgnoreCase))
            document.Schemas.Add(targetSchema);

        foreach (var domain in document.Domains.Where(d => !string.IsNullOrWhiteSpace(d.RawDataType)))
            domain.RawTypeDialect ??= source;
        document.TargetDialectVersions[source] = document.TargetDialectVersion;
        document.TargetDialect = target;
        document.TargetDialectVersion = version ?? document.TargetDialectVersions.GetValueOrDefault(target, DatabaseDialectDefaults.Version(target));
    }
}
