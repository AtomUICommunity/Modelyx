using System.Text;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.Dialects;

/// <summary>
/// Microsoft SQL Server 方言 DDL 生成器（首个核心验证方言），支持方括号标识符、IDENTITY、扩展属性注释及 RESTRICT 降级诊断。
/// </summary>
public sealed partial class SqlServerDdlGenerator : BaseDialectDdlGenerator
{
    /// <summary>
    /// 使用模型校验器初始化 SQL Server DDL 生成器。
    /// </summary>
    /// <param name="validator">模型校验器。</param>
    public SqlServerDdlGenerator(IModelValidator validator)
        : base(validator)
    {
    }

    /// <summary>
    /// 获取目标数据库方言：<see cref="DatabaseDialectKind.SqlServer"/>。
    /// </summary>
    public override DatabaseDialectKind Dialect => DatabaseDialectKind.SqlServer;

    /// <summary>
    /// 默认仅对保留字和非常规标识符添加方括号。
    /// </summary>
    protected override string QuoteIdentifier(string identifier)
        => SqlServerIdentifier.Format(identifier, _format?.QuoteAll == true);

    /// <summary>
    /// 为非 <c>dbo</c> 架构生成幂等的 SQL Server 架构创建语句。
    /// </summary>
    /// <param name="schema">架构名称。</param>
    /// <returns>架构创建语句；对内置 <c>dbo</c> 返回 <c>null</c>。</returns>
    protected override string? BuildCreateSchemaSql(string schema)
    {
        if (string.Equals(schema, "dbo", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string escaped = EscapeSqlLiteral(schema);
        return $"IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'{escaped}') EXEC(N'CREATE SCHEMA {EscapeSqlLiteral(QuoteIdentifier(schema))}');";
    }

    /// <summary>
    /// 将逻辑类型映射为 SQL Server 物理数据类型。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">方言诊断集合。</param>
    /// <returns>SQL Server 数据类型字符串。</returns>
    protected override string MapColumnDataType(Column column, List<ModelDiagnostic> diagnostics)
    {
        if (!string.IsNullOrWhiteSpace(column.DialectTypeOverride))
        {
            return column.DialectTypeOverride;
        }

        return column.LogicalType switch
        {
            LogicalDataType.Integer => "INT",
            LogicalDataType.BigInteger => "BIGINT",
            LogicalDataType.SmallInteger => "SMALLINT",
            LogicalDataType.Decimal => $"{(column.PreferNumeric ? "NUMERIC" : "DECIMAL")}({column.Precision ?? 18}, {column.EffectiveScale})",
            LogicalDataType.Double => "FLOAT",
            LogicalDataType.Boolean => "BIT",
            LogicalDataType.VarChar => $"VARCHAR({(column.Length is > 0 ? column.Length.Value.ToString() : "255")})",
            LogicalDataType.NVarChar => $"NVARCHAR({(column.Length is > 0 ? column.Length.Value.ToString() : "255")})",
            LogicalDataType.Char => $"CHAR({(column.Length is > 0 ? column.Length.Value.ToString() : "1")})",
            LogicalDataType.Text => "NVARCHAR(MAX)",
            LogicalDataType.Date => "DATE",
            LogicalDataType.DateTime => "DATETIME2",
            LogicalDataType.Timestamp => "DATETIMEOFFSET",
            LogicalDataType.Guid => "UNIQUEIDENTIFIER",
            LogicalDataType.Binary => $"VARBINARY({(column.Length is > 0 ? column.Length.Value.ToString() : "MAX")})",
            LogicalDataType.Json => "NVARCHAR(MAX)",
            _ => "NVARCHAR(255)"
        };
    }

    /// <summary>
    /// 构建单列在 SQL Server CREATE TABLE 中的定义片段（含 IDENTITY、NULL/NOT NULL 与 DEFAULT）。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>SQL Server 列定义片段。</returns>
    protected override string BuildColumnDefinition(Column column, List<ModelDiagnostic> diagnostics)
    {
        StringBuilder sb = new();
        sb.Append(QuoteIdentifier(column.Code).PadRight(_nameWidth)).Append(' ');
        string type = MapColumnDataType(column, diagnostics);
        if (_format != null && System.Text.RegularExpressions.Regex.IsMatch(type,
            @"^(?:bigint|int|smallint|tinyint|numeric|decimal|float|real|money|smallmoney|bit|date|datetime2?|datetimeoffset|smalldatetime|time|n?varchar|n?char|n?text|varbinary|binary|image|uniqueidentifier|timestamp|xml|rowversion)(?:\((?:[0-9, ]+|max)\))?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            type = Keyword(type.ToUpperInvariant().Replace(", ", ","));
        sb.Append(type.PadRight(_typeWidth));

        if (column.IsIdentity)
        {
            sb.Append(Keyword(" IDENTITY(1,1)"));
        }

        sb.Append(Keyword(column.IsNullable ? " NULL" : " NOT NULL"));

        if (!string.IsNullOrWhiteSpace(column.DefaultValue))
        {
            sb.Append($"{Keyword(" DEFAULT")} ({column.DefaultValue})");
        }

        return sb.ToString();
    }

    /// <summary>
    /// SQL Server 外键语法不直接支持 <c>RESTRICT</c>，自动降级为等效语义的 <c>NO ACTION</c> 并记录信息诊断。
    /// </summary>
    /// <param name="action">引用动作。</param>
    /// <param name="eventName">事件名。</param>
    /// <param name="fk">关联外键。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>SQL Server 合法的引用动作子句。</returns>
    protected override string? FormatReferentialAction(
        ReferentialAction action,
        string eventName,
        ForeignKey fk,
        List<ModelDiagnostic> diagnostics)
    {
        if (action == ReferentialAction.Restrict)
        {
            diagnostics.Add(new ModelDiagnostic(
                "DDL101",
                DiagnosticSeverity.Info,
                $"SQL Server 不直接支持 ON {eventName} RESTRICT，外键“{fk.ConstraintName}”已自动映射为 ON {eventName} NO ACTION。",
                fk.Id,
                fk.ConstraintName));
            return $"ON {eventName} NO ACTION";
        }

        return base.FormatReferentialAction(action, eventName, fk, diagnostics);
    }

    /// <summary>
    /// 使用 SQL Server <c>sys.sp_addextendedproperty</c> 生成表与列的中文描述注释语句。
    /// </summary>
    /// <param name="table">物理表对象。</param>
    /// <returns>扩展属性注释语句序列。</returns>
    protected override IEnumerable<DdlStatement> BuildCommentStatements(Table table)
    {
        string schemaName = string.IsNullOrWhiteSpace(table.Schema) ? "dbo" : table.Schema;
        string schema = EscapeSqlLiteral(schemaName);
        string tableName = EscapeSqlLiteral(table.Code);

        // 不把物理代码重复写入描述。显式注释优先于模型显示名。
        static string? Description(string? comment, string? display, string code) =>
            !string.IsNullOrWhiteSpace(comment) ? comment :
            string.IsNullOrWhiteSpace(display) || display == code ? null : display;

        string ReplaceDescription(string description, string? column)
        {
            // 仅删除当前表或列的描述。显式架构不依赖运行脚本的用户或默认架构。
            string objectName = EscapeSqlLiteral($"{QuoteIdentifier(schemaName)}.{QuoteIdentifier(table.Code)}");
            string path = $"N'SCHEMA', N'{schema}', N'TABLE', N'{tableName}'";
            string minor = "0";
            if (column != null)
            {
                string name = EscapeSqlLiteral(column);
                path += $", N'COLUMN', N'{name}'";
                minor = $"({Keyword("SELECT")} c.column_id {Keyword("FROM")} sys.columns c " +
                    $"{Keyword("WHERE")} c.object_id = p.major_id {Keyword("AND")} c.name = N'{name}')";
            }

            return $"""
                {Keyword("IF EXISTS")} ({Keyword("SELECT")} 1 {Keyword("FROM")} sys.extended_properties p
                    {Keyword("WHERE")} p.class = 1 {Keyword("AND")} p.name = N'MS_Description'
                      {Keyword("AND")} p.major_id = {Keyword("OBJECT_ID")}(N'{objectName}')
                      {Keyword("AND")} p.minor_id = {minor})
                {Keyword("BEGIN")}
                    {Keyword("EXECUTE")} sys.sp_dropextendedproperty N'MS_Description',
                        {path};
                {Keyword("END")}

                {Keyword("EXECUTE")} sys.sp_addextendedproperty N'MS_Description',
                    N'{EscapeSqlLiteral(description)}',
                    {path};
                """;
        }

        if (_format?.TableComments != false && Description(table.Comment, table.DisplayName, table.Code) is { } text)
            yield return new DdlStatement("Comment", $"表注释 {table.GetQualifiedCode()}", ReplaceDescription(text, null), table.Id);

        foreach (Column column in table.Columns)
        {
            if (_format?.ColumnComments != false && ColumnDescription(column) is { } label)
                yield return new DdlStatement("Comment", $"列注释 {table.GetQualifiedCode()}.{column.Code}", ReplaceDescription(label, column.Code), table.Id);
        }
    }
}
