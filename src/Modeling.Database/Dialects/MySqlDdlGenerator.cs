using System.Text;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.Dialects;

/// <summary>
/// MySQL 8.0 方言 DDL 生成器，支持反引号标识符、AUTO_INCREMENT、行内列注释与 InnoDB utf8mb4 表属性。
/// </summary>
public sealed class MySqlDdlGenerator : BaseDialectDdlGenerator
{
    /// <summary>
    /// 使用模型校验器初始化 MySQL DDL 生成器。
    /// </summary>
    /// <param name="validator">模型校验器。</param>
    public MySqlDdlGenerator(IModelValidator validator)
        : base(validator)
    {
    }

    /// <summary>
    /// 获取目标数据库方言：<see cref="DatabaseDialectKind.MySql"/>。
    /// </summary>
    public override DatabaseDialectKind Dialect => DatabaseDialectKind.MySql;

    /// <summary>
    /// 使用反引号定界符转义 MySQL 标识符。
    /// </summary>
    /// <param name="identifier">原始标识符。</param>
    /// <returns>反引号包裹的安全标识符。</returns>
    protected override string QuoteIdentifier(string identifier)
    {
        return $"`{identifier.Replace("`", "``", StringComparison.Ordinal)}`";
    }

    /// <summary>MySQL 的显式架构对应数据库；隐式架构在切换目标时已经转换为空。</summary>
    protected override string? BuildCreateSchemaSql(string schema)
    {
        return $"CREATE DATABASE IF NOT EXISTS {QuoteIdentifier(schema)} CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
    }

    /// <summary>
    /// 将逻辑类型映射为 MySQL 8.0 物理类型。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>MySQL 数据类型字符串。</returns>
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
            LogicalDataType.Decimal => $"DECIMAL({column.Precision ?? 18}, {column.Scale ?? 2})",
            LogicalDataType.Double => "DOUBLE",
            LogicalDataType.Boolean => "TINYINT(1)",
            LogicalDataType.VarChar => $"VARCHAR({(column.Length is > 0 ? column.Length.Value.ToString() : "255")})",
            LogicalDataType.NVarChar => $"VARCHAR({(column.Length is > 0 ? column.Length.Value.ToString() : "255")})",
            LogicalDataType.Char => $"CHAR({(column.Length is > 0 ? column.Length.Value.ToString() : "1")})",
            LogicalDataType.Text => "LONGTEXT",
            LogicalDataType.Date => "DATE",
            LogicalDataType.DateTime => "DATETIME",
            LogicalDataType.Timestamp => "TIMESTAMP",
            LogicalDataType.Guid => "CHAR(36)",
            LogicalDataType.Binary => $"VARBINARY({(column.Length is > 0 ? column.Length.Value.ToString() : "255")})",
            LogicalDataType.Json => "JSON",
            _ => "VARCHAR(255)"
        };
    }

    /// <summary>
    /// 构建 MySQL 列定义片段，内联输出 AUTO_INCREMENT、DEFAULT 与列级 COMMENT。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>MySQL 列定义片段。</returns>
    protected override string BuildColumnDefinition(Column column, List<ModelDiagnostic> diagnostics)
    {
        StringBuilder sb = new();
        sb.Append(QuoteIdentifier(column.Code)).Append(' ');
        sb.Append(MapColumnDataType(column, diagnostics));
        sb.Append(column.IsNullable ? " NULL" : " NOT NULL");

        if (column.IsIdentity)
        {
            sb.Append(" AUTO_INCREMENT");
        }

        if (!string.IsNullOrWhiteSpace(column.DefaultValue))
        {
            sb.Append($" DEFAULT {column.DefaultValue}");
        }

        if (!string.IsNullOrWhiteSpace(column.Comment))
        {
            sb.Append($" COMMENT '{EscapeSqlLiteral(column.Comment)}'");
        }

        return sb.ToString();
    }

    /// <summary>
    /// 输出 MySQL 表级存储引擎、utf8mb4 字符集与表注释尾缀。
    /// </summary>
    /// <param name="table">物理表对象。</param>
    /// <returns>建表语句尾缀。</returns>
    protected override string BuildTableSuffix(Table table)
    {
        StringBuilder sb = new(") ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
        if (!string.IsNullOrWhiteSpace(table.Comment))
        {
            sb.Append($" COMMENT='{EscapeSqlLiteral(table.Comment)}'");
        }

        return sb.ToString();
    }
}
