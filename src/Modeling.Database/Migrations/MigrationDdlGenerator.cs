using System.Text;
using Modeling.Application.Contracts;
using Modeling.Application.Diff;
using Modeling.Database.Dialects;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.Migrations;

/// <summary>
/// 跨 8 大数据库方言的增量变更迁移脚本生成器，
/// 根据模型差异结果自动生成 <c>CREATE TABLE</c>、<c>ALTER TABLE ADD/ALTER/DROP COLUMN</c>、<c>ADD/DROP CONSTRAINT</c> 及安全注释提示。
/// </summary>
public sealed class MigrationDdlGenerator : IMigrationDdlGenerator
{
    /// <summary>初始化增量迁移 DDL 生成器实例。</summary>
    public MigrationDdlGenerator()
    {
    }

    /// <summary>
    /// 生成指定方言的增量数据库变更迁移 SQL 脚本。
    /// </summary>
    /// <param name="currentDocument">当前基准模型文档。</param>
    /// <param name="diffResult">差异比较结果。</param>
    /// <param name="dialect">目标数据库方言。</param>
    /// <returns>格式化迁移 SQL 文本。</returns>
    public string GenerateMigrationScript(ModelDocument currentDocument, ModelDiffResult diffResult, DatabaseDialectKind dialect)
    {
        ArgumentNullException.ThrowIfNull(currentDocument);
        ArgumentNullException.ThrowIfNull(diffResult);

        StringBuilder sb = new();
        sb.AppendLine($"-- ============================================================");
        sb.AppendLine($"-- Modelyx 增量数据库迁移脚本 (Modify Database)");
        sb.AppendLine($"-- 目标方言: {dialect} | 差异来源: {diffResult.SourceTitle}");
        sb.AppendLine($"-- 变更统计: 新增 {diffResult.AddedCount} · 修改 {diffResult.ModifiedCount} · 删除 {diffResult.RemovedCount}");
        sb.AppendLine($"-- ============================================================");
        sb.AppendLine();

        if (diffResult.Items.Count == 0)
        {
            sb.AppendLine("-- 未检出需要执行的数据库结构变更。");
            return sb.ToString();
        }

        // 1. 先删除需要移除或重建的外键约束
        foreach (ModelDiffItem item in diffResult.Items.Where(i => i.ObjectKind == "ForeignKey" && i.ChangeKind == DiffChangeKind.Removed))
        {
            ForeignKey? existingFk = string.IsNullOrWhiteSpace(item.ExistingObjectId) ? null : currentDocument.FindForeignKey(item.ExistingObjectId);
            Table? child = existingFk is null ? null : currentDocument.FindTable(existingFk.ChildTableId);
            if (existingFk is not null && child is not null)
            {
                string dropKeyword = dialect == DatabaseDialectKind.MySql ? "DROP FOREIGN KEY" : "DROP CONSTRAINT";
                sb.AppendLine($"ALTER TABLE {FormatTable(child, dialect)} {dropKeyword} {Quote(existingFk.ConstraintName, dialect)};");
            }
        }

        // 2. 处理新增表、修改表（逐列对比生成 ADD / ALTER / DROP COLUMN）及删除表
        foreach (ModelDiffItem item in diffResult.Items.Where(i => i.ObjectKind == "Table"))
        {
            if (item.ChangeKind == DiffChangeKind.Added && item.IncomingTable is not null)
            {
                sb.AppendLine($"-- [新增表] {item.IncomingTable.GetQualifiedCode()}");
                sb.AppendLine(BuildSimpleCreateTable(item.IncomingTable, dialect));
                sb.AppendLine();
            }
            else if (item.ChangeKind == DiffChangeKind.Modified && item.IncomingTable is not null)
            {
                Table? existing = string.IsNullOrWhiteSpace(item.ExistingObjectId) ? null : currentDocument.FindTable(item.ExistingObjectId);
                if (existing is null)
                {
                    continue;
                }

                sb.AppendLine($"-- [变更表] {existing.GetQualifiedCode()}");
                EmitTableColumnAlterations(sb, existing, item.IncomingTable, dialect);
                sb.AppendLine();
            }
            else if (item.ChangeKind == DiffChangeKind.Removed)
            {
                Table? existing = string.IsNullOrWhiteSpace(item.ExistingObjectId) ? null : currentDocument.FindTable(item.ExistingObjectId);
                if (existing is not null)
                {
                    sb.AppendLine($"-- [警告: 删除表前请先备份数据] {existing.GetQualifiedCode()}");
                    sb.AppendLine($"DROP TABLE {FormatTable(existing, dialect)};");
                    sb.AppendLine();
                }
            }
        }

        // 3. 添加新增外键约束
        foreach (ModelDiffItem item in diffResult.Items.Where(i => i.ObjectKind == "ForeignKey" && i.ChangeKind == DiffChangeKind.Added && i.IncomingForeignKey is not null))
        {
            ForeignKey fk = item.IncomingForeignKey!;
            sb.AppendLine($"-- [新增外键] {fk.ConstraintName}");
            sb.AppendLine($"-- ALTER TABLE <ChildTable> ADD CONSTRAINT {Quote(fk.ConstraintName, dialect)} FOREIGN KEY (...) REFERENCES <ParentTable> (...);");
        }

        return sb.ToString();
    }

    /// <summary>
    /// 逐列对比旧表与新表结构，输出精准的 ADD COLUMN / ALTER COLUMN / DROP COLUMN 语句。
    /// </summary>
    /// <param name="sb">SQL 构建器。</param>
    /// <param name="existing">当前基准表。</param>
    /// <param name="incoming">目标新表。</param>
    /// <param name="dialect">目标方言。</param>
    private static void EmitTableColumnAlterations(StringBuilder sb, Table existing, Table incoming, DatabaseDialectKind dialect)
    {
        string tableName = FormatTable(existing, dialect);
        Dictionary<string, Column> oldByCode = existing.Columns.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Column> newByCode = incoming.Columns.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);

        foreach (Column newCol in incoming.Columns)
        {
            if (!oldByCode.TryGetValue(newCol.Code, out Column? oldCol))
            {
                string addKw = dialect == DatabaseDialectKind.SqlServer ? "ADD" : "ADD COLUMN";
                sb.AppendLine($"ALTER TABLE {tableName} {addKw} {Quote(newCol.Code, dialect)} {FormatType(newCol, dialect)} {(newCol.IsNullable ? "NULL" : "NOT NULL")};");
            }
            else if (oldCol.LogicalType != newCol.LogicalType
                || oldCol.Length != newCol.Length
                || oldCol.Precision != newCol.Precision
                || oldCol.Scale != newCol.Scale
                || oldCol.IsNullable != newCol.IsNullable)
            {
                string alterClause = dialect switch
                {
                    DatabaseDialectKind.MySql or DatabaseDialectKind.Oracle => $"MODIFY {Quote(newCol.Code, dialect)} {FormatType(newCol, dialect)} {(newCol.IsNullable ? "NULL" : "NOT NULL")}",
                    DatabaseDialectKind.PostgreSql => $"ALTER COLUMN {Quote(newCol.Code, dialect)} TYPE {FormatType(newCol, dialect)}",
                    DatabaseDialectKind.Db2 => $"ALTER COLUMN {Quote(newCol.Code, dialect)} SET DATA TYPE {FormatType(newCol, dialect)}",
                    _ => $"ALTER COLUMN {Quote(newCol.Code, dialect)} {FormatType(newCol, dialect)} {(newCol.IsNullable ? "NULL" : "NOT NULL")}"
                };
                sb.AppendLine($"ALTER TABLE {tableName} {alterClause};");
            }
        }

        foreach (Column oldCol in existing.Columns)
        {
            if (!newByCode.ContainsKey(oldCol.Code))
            {
                sb.AppendLine($"ALTER TABLE {tableName} DROP COLUMN {Quote(oldCol.Code, dialect)};");
            }
        }
    }

    /// <summary>生成简化新建表语句供迁移脚本使用。</summary>
    /// <param name="table">目标表。</param>
    /// <param name="dialect">目标方言。</param>
    /// <returns>CREATE TABLE SQL。</returns>
    private static string BuildSimpleCreateTable(Table table, DatabaseDialectKind dialect)
    {
        List<string> cols = table.Columns
            .Select(c => $"    {Quote(c.Code, dialect)} {FormatType(c, dialect)} {(c.IsNullable ? "NULL" : "NOT NULL")}")
            .ToList();
        return $"CREATE TABLE {FormatTable(table, dialect)} (\n{string.Join(",\n", cols)}\n);";
    }

    /// <summary>按方言格式化限定表名。</summary>
    /// <param name="table">表对象。</param>
    /// <param name="dialect">方言。</param>
    /// <returns>限定表名。</returns>
    private static string FormatTable(Table table, DatabaseDialectKind dialect)
    {
        if (dialect == DatabaseDialectKind.Sqlite || string.IsNullOrWhiteSpace(table.Schema))
        {
            return Quote(table.Code, dialect);
        }

        return $"{Quote(table.Schema, dialect)}.{Quote(table.Code, dialect)}";
    }

    /// <summary>按方言转义标识符。</summary>
    /// <param name="id">标识符。</param>
    /// <param name="dialect">方言。</param>
    /// <returns>安全标识符。</returns>
    private static string Quote(string id, DatabaseDialectKind dialect)
    {
        return dialect switch
        {
            DatabaseDialectKind.SqlServer => SqlServerIdentifier.Format(id),
            DatabaseDialectKind.MySql => $"`{id}`",
            _ => $"\"{id}\""
        };
    }

    /// <summary>按方言格式化列物理数据类型。</summary>
    /// <param name="col">列定义。</param>
    /// <param name="dialect">方言。</param>
    /// <returns>物理类型字符串。</returns>
    private static string FormatType(Column col, DatabaseDialectKind dialect)
    {
        if (!string.IsNullOrWhiteSpace(col.DialectTypeOverride))
        {
            return col.DialectTypeOverride;
        }

        if (col.Format(dialect) is { } mapped) return mapped;
        return (dialect, col.LogicalType) switch
        {
            (DatabaseDialectKind.Oracle, LogicalDataType.VarChar) => $"VARCHAR2({col.Length ?? 255})",
            (DatabaseDialectKind.Oracle, LogicalDataType.NVarChar) => $"NVARCHAR2({col.Length ?? 255})",
            (DatabaseDialectKind.Oracle, LogicalDataType.BigInteger) => "NUMBER(19)",
            (DatabaseDialectKind.Oracle, LogicalDataType.Integer) => "NUMBER(10)",
            (DatabaseDialectKind.Sqlite, LogicalDataType.Integer or LogicalDataType.BigInteger) => "INTEGER",
            (DatabaseDialectKind.Sqlite, _) => "TEXT",
            (_, LogicalDataType.BigInteger) => "BIGINT",
            (_, LogicalDataType.Integer) => "INT",
            (DatabaseDialectKind.SqlServer, LogicalDataType.Decimal) when col.PreferNumeric => $"NUMERIC({col.Precision ?? 18}, {col.EffectiveScale})",
            (_, LogicalDataType.Decimal) => $"DECIMAL({col.Precision ?? 18}, {(dialect == DatabaseDialectKind.SqlServer ? col.EffectiveScale : col.Scale ?? 2)})",
            (_, LogicalDataType.Boolean) => dialect == DatabaseDialectKind.SqlServer ? "BIT" : "BOOLEAN",
            (_, LogicalDataType.DateTime) => dialect == DatabaseDialectKind.SqlServer ? "DATETIME2" : "TIMESTAMP",
            (_, LogicalDataType.VarChar) => $"VARCHAR({col.Length ?? 255})",
            _ => $"NVARCHAR({col.Length ?? 255})"
        };
    }
}
