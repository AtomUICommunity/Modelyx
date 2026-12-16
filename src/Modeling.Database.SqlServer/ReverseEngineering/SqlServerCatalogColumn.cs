using System.Globalization;
using Microsoft.Data.SqlClient;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.SqlServer.ReverseEngineering;

/// <summary>
/// 将 SQL Server 列目录映射为 PDM 字段，保留已识别类型的参数和需要原样生成的类型名称。
/// </summary>
internal static class SqlServerCatalogColumn
{
    /// <summary>
    /// 读取当前位置的列目录行，并报告当前物理模型无法表达的列属性。
    /// </summary>
    /// <param name="row">来自列目录结果集的活动读取器。</param>
    /// <param name="table">用于诊断定位的所属表。</param>
    /// <param name="diagnostics">接收映射损失说明的诊断列表。</param>
    /// <returns>可加入目标表列集合的定义。</returns>
    public static Column Read(SqlDataReader row, Table table, List<ModelDiagnostic> diagnostics)
    {
        string name = row.GetString(2);
        string declaredType = row.GetString(3);
        string baseType = row.GetString(5).ToLowerInvariant();
        int storageLength = row.GetInt32(6);
        int precision = row.GetInt32(7);
        int scale = row.GetInt32(8);
        bool isUserDefined = row.GetBoolean(16);
        LogicalDataType logical = baseType switch
        {
            "int" => LogicalDataType.Integer,
            "bigint" => LogicalDataType.BigInteger,
            "smallint" or "tinyint" => LogicalDataType.SmallInteger,
            "decimal" or "numeric" or "money" or "smallmoney" => LogicalDataType.Decimal,
            "float" or "real" => LogicalDataType.Double,
            "bit" => LogicalDataType.Boolean,
            "varchar" when storageLength >= 0 => LogicalDataType.VarChar,
            "nvarchar" when storageLength >= 0 => LogicalDataType.NVarChar,
            "char" or "nchar" => LogicalDataType.Char,
            "date" => LogicalDataType.Date,
            "datetime" or "datetime2" or "smalldatetime" => LogicalDataType.DateTime,
            "time" or "datetimeoffset" => LogicalDataType.Timestamp,
            "uniqueidentifier" => LogicalDataType.Guid,
            "binary" or "varbinary" or "image" or "timestamp" or "rowversion" => LogicalDataType.Binary,
            "json" => LogicalDataType.Json,
            _ => LogicalDataType.Text
        };

        Column column = new()
        {
            Code = name,
            DisplayName = name,
            Comment = row.IsDBNull(13) ? string.Empty : row.GetString(13),
            LogicalType = logical,
            Length = storageLength > 0 && logical is LogicalDataType.VarChar or LogicalDataType.NVarChar or LogicalDataType.Char or LogicalDataType.Binary
                ? baseType is "nvarchar" or "nchar" ? storageLength / 2 : storageLength
                : null,
            Precision = logical == LogicalDataType.Decimal ? precision : null,
            Scale = logical == LogicalDataType.Decimal ? scale : null,
            IsNullable = row.GetBoolean(9),
            IsIdentity = row.GetBoolean(10),
            DefaultValue = row.IsDBNull(12) ? null : row.GetString(12),
            DialectTypeOverride = GetTypeOverride(declaredType, baseType, row.IsDBNull(4) ? "dbo" : row.GetString(4),
                isUserDefined, storageLength, precision, scale)
        };

        // 对不支持的表达式与类型依赖提示人工核对，避免把兼容映射误作等价 DDL。
        if (row.GetBoolean(11))
        {
            diagnostics.Add(new ModelDiagnostic("SQLCAT101", DiagnosticSeverity.Warning,
                $"列“{table.GetQualifiedCode()}.{name}”是计算列，快照仅保留结果类型。", column.Id));
        }
        if (isUserDefined)
        {
            diagnostics.Add(new ModelDiagnostic("SQLCAT102", DiagnosticSeverity.Warning,
                $"列“{table.GetQualifiedCode()}.{name}”引用用户定义类型，生成脚本前请准备该类型。", column.Id));
        }
        if (column.IsIdentity && (row.IsDBNull(14) || row.IsDBNull(15)
                                 || !string.Equals(row.GetString(14), "1", StringComparison.Ordinal)
                                 || !string.Equals(row.GetString(15), "1", StringComparison.Ordinal)))
        {
            diagnostics.Add(new ModelDiagnostic("SQLCAT103", DiagnosticSeverity.Warning,
                $"列“{table.GetQualifiedCode()}.{name}”使用自定义自增种子或步长，当前模型以默认值生成。", column.Id));
        }

        return column;
    }

    /// <summary>
    /// 为默认生成器不能准确重建的 SQL Server 类型构造物理类型文本。
    /// </summary>
    /// <param name="declared">列声明使用的原始类型。</param>
    /// <param name="baseType">规范化的目录基础类型。</param>
    /// <param name="schema">用户类型的所属架构。</param>
    /// <param name="isUserDefined">是否为 SQL Server 用户定义类型。</param>
    /// <param name="length">目录以字节表示的长度。</param>
    /// <param name="precision">定点数或浮点数的精度。</param>
    /// <param name="scale">小数位或时间类型的精度。</param>
    /// <returns>物理类型覆盖值。默认生成结果等效时为空。</returns>
    private static string? GetTypeOverride(string declared, string baseType, string schema, bool isUserDefined,
        int length, int precision, int scale)
    {
        if (isUserDefined)
        {
            return $"[{schema.Replace("]", "]]", StringComparison.Ordinal)}].[{declared.Replace("]", "]]", StringComparison.Ordinal)}]";
        }
        if (string.Equals(declared, "sysname", StringComparison.OrdinalIgnoreCase))
        {
            return "SYSNAME";
        }

        return baseType switch
        {
            "int" or "bigint" or "smallint" or "decimal" or "bit" or "char" or "date" or "uniqueidentifier" or "varbinary" => null,
            "varchar" when length >= 0 => null,
            "nvarchar" => null,
            "datetime2" or "datetimeoffset" when scale == 7 => null,
            "float" when precision == 53 => null,
            "varchar" => "VARCHAR(MAX)",
            "nchar" => FormattableString.Invariant($"NCHAR({length / 2})"),
            "binary" => FormattableString.Invariant($"BINARY({length})"),
            "numeric" => FormattableString.Invariant($"NUMERIC({precision}, {scale})"),
            "datetime2" or "datetimeoffset" or "time" => string.Create(CultureInfo.InvariantCulture, $"{baseType.ToUpperInvariant()}({scale})"),
            "float" => FormattableString.Invariant($"FLOAT({precision})"),
            _ => baseType.ToUpperInvariant()
        };
    }
}
