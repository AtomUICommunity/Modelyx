using Modeling.Domain.Shared;

namespace Modeling.Domain.Physical;

/// <summary>保留通用逻辑类型无法区分的 CDM 子类型，切换目标库时重新计算声明。</summary>
public static class ConceptualColumnType
{
    /// <summary>从内联长度或精度前提取原生代码，不拼接用户提供的 SQL。</summary>
    public static string? Family(string? raw, LogicalDataType type)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (raw == "<UNDEF>") return raw;
        if (type == LogicalDataType.NVarChar && System.Text.RegularExpressions.Regex.IsMatch(raw, @"^[a-zA-Z_][a-zA-Z_0-9]{0,127}(\.[a-zA-Z_][a-zA-Z_0-9]{0,127})?\z")
            && !System.Text.RegularExpressions.Regex.IsMatch(raw, @"^(VMBT|MBT|NVARCHAR|NCHAR)(MAX|[0-9]*)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return raw;
        if (type == LogicalDataType.NVarChar && raw.Contains('_')) return null;
        var code = new string(raw.Trim().TakeWhile(char.IsAsciiLetter).ToArray()).ToUpperInvariant();
        return code switch
        {
            "TINYINT" => "BT", "REAL" => "SF", "MONEY" => "MN", "TIME" => "T",
            "NCHAR" => "MBT", "BINARY" => "BIN", _ => code
        };
    }

    /// <summary>模型转换、标准类型选择和审计字段共用同一组物理列参数。</summary>
    public static void ApplyStandardType(this Column column, LogicalDataType type, string? raw, int? length, int? precision, int? scale, DatabaseDialectKind dialect)
    {
        column.LogicalType = type;
        bool wasSerial = column.ConceptualType == "NO";
        column.ConceptualType = ConceptualColumnType.Family(raw, type);
        column.Length = column.ConceptualType is "VAMAX" or "VMBTMAX" or "VBINMAX" or "DT" or "D" or "T" or "TS"
            ? null : length;
        column.Precision = precision;
        // 其他方言生成器可能将 null 解释为两位小数，保留原来的零位语义。
        column.Scale = scale ?? (dialect != DatabaseDialectKind.SqlServer && type == LogicalDataType.Decimal && precision.HasValue ? 0 : null);
        column.PreferNumeric = type == LogicalDataType.Decimal
            && raw?.StartsWith("N", StringComparison.OrdinalIgnoreCase) == true;
        if (wasSerial || column.ConceptualType == "NO")
            column.IsIdentity = column.ConceptualType == "NO";
        if (column.ConceptualType == "NO")
        {
            column.Precision ??= 18;
            column.Scale = 0;
        }
        if (column.IsIdentity) column.IsNullable = false;
    }

    /// <summary>只覆盖需要区分的族，其余沿用各方言的默认映射。</summary>
    public static string? Format(this Column column, DatabaseDialectKind dialect)
    {
        string? code = column.ConceptualType;
        int size = column.Length ?? 1;
        bool sql = dialect == DatabaseDialectKind.SqlServer;
        bool binary = column.LogicalType == LogicalDataType.Binary;
        if (code is "VAMAX" or "VMBTMAX" or "VBINMAX" && column.Length is null &&
            (code, column.LogicalType) is ("VAMAX", LogicalDataType.VarChar) or ("VMBTMAX", LogicalDataType.NVarChar) or ("VBINMAX", LogicalDataType.Binary))
        {
            return dialect switch
            {
                DatabaseDialectKind.SqlServer => binary ? "VARBINARY(MAX)" : code == "VMBTMAX" ? "NVARCHAR(MAX)" : "VARCHAR(MAX)",
                DatabaseDialectKind.PostgreSql => binary ? "BYTEA" : "TEXT",
                DatabaseDialectKind.MySql => binary ? "LONGBLOB" : "LONGTEXT",
                DatabaseDialectKind.Oracle or DatabaseDialectKind.SapHana => binary ? "BLOB" : code == "VMBTMAX" ? "NCLOB" : "CLOB",
                DatabaseDialectKind.SqlAnywhere => binary ? "LONG BINARY" : code == "VMBTMAX" ? "LONG NVARCHAR" : "LONG VARCHAR",
                DatabaseDialectKind.Db2 => binary ? "BLOB" : "CLOB",
                _ => binary ? "BLOB" : "TEXT"
            };
        }

        if (sql && column.LogicalType == LogicalDataType.NVarChar && code != null &&
            code is not ("VMBT" or "VMBTMAX" or "MBT" or "" or "NVARCHAR") &&
            System.Text.RegularExpressions.Regex.IsMatch(code, @"^[a-zA-Z_][a-zA-Z_0-9]{0,127}(\.[a-zA-Z_][a-zA-Z_0-9]{0,127})?\z"))
            return string.Join(".", code.Split('.').Select(part => $"[{part}]"));
        return (code, column.LogicalType) switch
        {
            // 显式零与未填写的小数位采用不同声明，单参数定点数的实际小数位仍为零。
            (_, LogicalDataType.Decimal) when column.Precision.HasValue && column.Scale == null && code != "MN" && sql
                => $"{(column.PreferNumeric ? "NUMERIC" : "DECIMAL")}({column.Precision})",
            ("BT", LogicalDataType.SmallInteger) when sql || dialect == DatabaseDialectKind.MySql => "TINYINT",
            ("SF", LogicalDataType.Double) when sql || dialect == DatabaseDialectKind.PostgreSql => "REAL",
            ("LF", LogicalDataType.Double) when sql => "DOUBLE PRECISION",
            ("F", LogicalDataType.Double) when sql && column.Precision.HasValue => $"FLOAT({column.Precision})",
            ("MN", LogicalDataType.Decimal) when sql || dialect == DatabaseDialectKind.PostgreSql => "MONEY",
            ("MBT", LogicalDataType.NVarChar) when sql || dialect == DatabaseDialectKind.Oracle => $"NCHAR({size})",
            ("LA" or "LVA", LogicalDataType.VarChar) when sql => $"VARCHAR({size})",
            ("TXT", LogicalDataType.Text) when sql => "TEXT",
            ("BIN" or "LBIN", LogicalDataType.Binary) when sql => $"BINARY({size})",
            ("PIC" or "BMP" or "OLE", LogicalDataType.Binary) when sql => "IMAGE",
            ("T", LogicalDataType.DateTime) when sql => "TIME",
            ("DT", LogicalDataType.DateTime) when sql => "DATETIME",
            ("T", LogicalDataType.DateTime) when dialect is DatabaseDialectKind.MySql or DatabaseDialectKind.PostgreSql or DatabaseDialectKind.Db2 or DatabaseDialectKind.SapHana => "TIME",
            ("TS", LogicalDataType.Timestamp) when sql => "TIMESTAMP",
            ("IVL", LogicalDataType.Text) when dialect == DatabaseDialectKind.Oracle => "INTERVAL DAY TO SECOND",
            ("IVL", LogicalDataType.Text) when dialect == DatabaseDialectKind.PostgreSql => "INTERVAL",
            _ => null
        };
    }
}
