using System.Text;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.Dialects;

/// <summary>
/// SQLite 3 方言 DDL 生成器，支持标准双引号标识符、INTEGER/TEXT/REAL/BLOB 类型亲和性、CHECK 与过滤索引。
/// </summary>
public sealed class SqliteDdlGenerator : BaseDialectDdlGenerator
{
    /// <summary>初始化 SQLite 3 DDL 生成器。</summary>
    /// <param name="validator">模型校验器。</param>
    public SqliteDdlGenerator(IModelValidator validator)
        : base(validator)
    {
    }

    /// <summary>获取目标数据库方言：<see cref="DatabaseDialectKind.Sqlite"/>。</summary>
    public override DatabaseDialectKind Dialect => DatabaseDialectKind.Sqlite;

    /// <summary>使用 SQLite 双引号转义标识符。</summary>
    /// <param name="identifier">原始标识符。</param>
    /// <returns>安全标识符。</returns>
    protected override string QuoteIdentifier(string identifier)
    {
        return $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    /// <summary>SQLite 默认单库无多架构前缀，直接返回表标识符。</summary>
    /// <param name="table">物理表对象。</param>
    /// <returns>表标识符。</returns>
    protected override string FormatTableName(Table table) => QuoteIdentifier(table.Code);

    /// <summary>SQLite 不支持 CREATE SCHEMA。</summary>
    /// <param name="schema">架构名称。</param>
    /// <returns>返回 <c>null</c>。</returns>
    protected override string? BuildCreateSchemaSql(string schema) => null;

    /// <summary>SQLite 不支持独立 CREATE SEQUENCE 对象。</summary>
    /// <param name="sequence">序列对象。</param>
    /// <returns>返回 <c>null</c>。</returns>
    protected override string? BuildCreateSequenceSql(DatabaseSequence sequence) => null;

    /// <summary>将逻辑类型映射为 SQLite 亲和类型。</summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>SQLite 数据类型。</returns>
    protected override string MapColumnDataType(Column column, List<ModelDiagnostic> diagnostics)
    {
        if (!string.IsNullOrWhiteSpace(column.DialectTypeOverride))
        {
            return column.DialectTypeOverride;
        }

        return column.LogicalType switch
        {
            LogicalDataType.Integer or LogicalDataType.BigInteger or LogicalDataType.SmallInteger or LogicalDataType.Boolean => "INTEGER",
            LogicalDataType.Decimal or LogicalDataType.Double => "REAL",
            LogicalDataType.Binary => "BLOB",
            _ => "TEXT"
        };
    }

    /// <summary>构建 SQLite 单列定义。</summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>列定义片段。</returns>
    protected override string BuildColumnDefinition(Column column, List<ModelDiagnostic> diagnostics)
    {
        StringBuilder sb = new();
        sb.Append(QuoteIdentifier(column.Code)).Append(' ').Append(MapColumnDataType(column, diagnostics));
        sb.Append(column.IsNullable ? " NULL" : " NOT NULL");
        if (!string.IsNullOrWhiteSpace(column.DefaultValue))
        {
            sb.Append($" DEFAULT {column.DefaultValue}");
        }

        return sb.ToString();
    }

    /// <summary>SQLite 要求被引用的父列组成一个完整的主键、候选键或非过滤唯一索引。</summary>
    protected override string? BuildForeignKeyClause(ForeignKey fk, Table parentTable, Table childTable, List<ModelDiagnostic> diagnostics)
    {
        var parentColumns = fk.ColumnPairs.Select(p => p.ParentColumnId).ToHashSet(StringComparer.Ordinal);
        var uniqueKeys = parentTable.Keys.Select(k => k.ColumnIds.AsEnumerable())
            .Concat(parentTable.Indexes.Where(i => i.IsUnique && !i.IsDisabled && string.IsNullOrWhiteSpace(i.FilterExpression))
                .Select(i => i.Columns.Select(c => c.ColumnId)));
        if (parentColumns.Count != fk.ColumnPairs.Count || !uniqueKeys.Any(key => key.Count() == parentColumns.Count && parentColumns.SetEquals(key)))
        {
            diagnostics.Add(new("DDL010", DiagnosticSeverity.Error,
                $"SQLite 引用“{fk.ConstraintName}”的父列必须组成表“{parentTable.Code}”的完整主键或唯一键。", fk.Id));
            return null;
        }
        return base.BuildForeignKeyClause(fk, parentTable, childTable, diagnostics);
    }
}
