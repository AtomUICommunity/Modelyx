using System.Text;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.Dialects;

/// <summary>
/// 为 SQL Anywhere 16 生成建表、索引、外键角色及注释语句。
/// </summary>
/// <param name="validator">提供目标方言的物理对象校验规则。</param>
public sealed class SqlAnywhereDdlGenerator(IModelValidator validator) : BaseDialectDdlGenerator(validator)
{
    /// <summary>
    /// 获取本生成器对应的 SQL Anywhere 方言。
    /// </summary>
    public override DatabaseDialectKind Dialect => DatabaseDialectKind.SqlAnywhere;

    /// <inheritdoc />
    protected override string QuoteIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    /// <summary>
    /// 保留模型中的所有者限定名。SQL Anywhere 的所有者是已存在的用户或角色，无须为普通建表脚本创建账号。
    /// </summary>
    /// <param name="schema">模型引用的数据库对象所有者。</param>
    /// <returns>目录语句始终为空，表名限定由公共表名格式负责。</returns>
    protected override string? BuildCreateSchemaSql(string schema) => null;

    /// <inheritdoc />
    protected override string MapColumnDataType(Column column, List<ModelDiagnostic> diagnostics)
    {
        if (!string.IsNullOrWhiteSpace(column.DialectTypeOverride))
        {
            return column.DialectTypeOverride;
        }

        return column.LogicalType switch
        {
            LogicalDataType.Integer => "INTEGER",
            LogicalDataType.BigInteger => "BIGINT",
            LogicalDataType.SmallInteger => "SMALLINT",
            LogicalDataType.Decimal when column.Precision is null && column.Scale is null && !column.IsIdentity => "NUMERIC",
            LogicalDataType.Decimal => FormattableString.Invariant($"NUMERIC({column.Precision ?? 30}, {column.Scale ?? 0})"),
            LogicalDataType.Double => "DOUBLE PRECISION",
            LogicalDataType.Boolean => "BIT",
            LogicalDataType.Char => FormattableString.Invariant($"CHAR({column.Length ?? 1})"),
            LogicalDataType.VarChar => FormattableString.Invariant($"VARCHAR({column.Length ?? 255})"),
            LogicalDataType.NVarChar => FormattableString.Invariant($"NVARCHAR({column.Length ?? 255})"),
            LogicalDataType.Date => "DATE",
            LogicalDataType.DateTime => "TIMESTAMP",
            LogicalDataType.Timestamp => "TIMESTAMP WITH TIME ZONE",
            LogicalDataType.Guid => "UNIQUEIDENTIFIER",
            LogicalDataType.Binary when column.Length is > 0 => FormattableString.Invariant($"VARBINARY({column.Length})"),
            LogicalDataType.Binary => "LONG BINARY",
            LogicalDataType.Json => ReportJsonStorage(column, diagnostics),
            _ => "LONG NVARCHAR"
        };
    }

    /// <summary>
    /// 映射 JSON 逻辑列的物理存储，并明确标记原生类型往返的限制。
    /// </summary>
    /// <param name="column">使用 JSON 逻辑类型的模型列。</param>
    /// <param name="diagnostics">接收存储降级诊断的集合。</param>
    /// <returns>用于保存 Unicode JSON 文本的物理类型。</returns>
    private static string ReportJsonStorage(Column column, List<ModelDiagnostic> diagnostics)
    {
        diagnostics.Add(new ModelDiagnostic("DDL401", DiagnosticSeverity.Warning,
            $"SQL Anywhere 16 的列“{column.Code}”以长 Unicode 文本存储 JSON。", column.Id));
        return "LONG NVARCHAR";
    }

    /// <inheritdoc />
    protected override string BuildColumnDefinition(Column column, List<ModelDiagnostic> diagnostics)
    {
        StringBuilder statement = new();
        statement.Append(QuoteIdentifier(column.Code)).Append(' ').Append(MapColumnDataType(column, diagnostics));
        statement.Append(column.IsNullable ? " NULL" : " NOT NULL");
        if (column.IsIdentity)
        {
            statement.Append(" DEFAULT AUTOINCREMENT");
        }
        else if (!string.IsNullOrWhiteSpace(column.DefaultValue))
        {
            statement.Append(" DEFAULT ").Append(column.DefaultValue);
        }

        return statement.ToString();
    }

    /// <inheritdoc />
    protected override string? FormatReferentialAction(ReferentialAction action, string eventName,
        ForeignKey fk, List<ModelDiagnostic> diagnostics)
    {
        // 无显式动作时数据库使用默认 RESTRICT，生成器只输出用户明确设置的动作。
        return action == ReferentialAction.NoAction ? null : base.FormatReferentialAction(action, eventName, fk, diagnostics);
    }

    /// <inheritdoc />
    protected override IEnumerable<DdlStatement> BuildCommentStatements(Table table)
    {
        string tableName = FormatTableName(table);
        if (!string.IsNullOrWhiteSpace(table.Comment))
        {
            yield return new DdlStatement("Comment", $"表注释 {table.GetQualifiedCode()}",
                $"COMMENT ON TABLE {tableName} IS '{EscapeSqlLiteral(table.Comment)}';", table.Id);
        }

        foreach (Column column in table.Columns)
        {
            if (ColumnDescription(column) is not { } description) continue;
            yield return new DdlStatement("Comment", $"列注释 {table.GetQualifiedCode()}.{column.Code}",
                $"COMMENT ON COLUMN {tableName}.{QuoteIdentifier(column.Code)} IS '{EscapeSqlLiteral(description)}';", column.Id);
        }
    }
}
