using Modeling.Domain.Configuration;
using Modeling.Domain.Shared;

namespace Modeling.Database.Dialects;

/// <summary>
/// 内置企业级 DBMS 资源配置库，除 8 大核心数据库外额外提供 Snowflake、BigQuery、Redshift、ClickHouse、MariaDB 与 Teradata 动态类型映射模板。
/// </summary>
public static class BuiltinDbmsProfileCatalog
{
    /// <summary>
    /// 获取全部 14 套企业级 DBMS <c>.xdb</c> 配置预设列表（可直接加载进模型并动态驱动 DDL 生成）。
    /// </summary>
    /// <returns>内置 <see cref="DbmsProfile"/> 集合。</returns>
    public static IReadOnlyList<DbmsProfile> GetAllPresets() =>
    [
        Create("SQL Server 2022 标准规范 (.xdb)", DatabaseDialectKind.SqlServer, [
            Rule(LogicalDataType.NVarChar, "NVARCHAR({len})"), Rule(LogicalDataType.Guid, "UNIQUEIDENTIFIER"), Rule(LogicalDataType.Json, "NVARCHAR(MAX)")
        ]),
        Create("PostgreSQL 16 标准规范 (.xdb)", DatabaseDialectKind.PostgreSql, [
            Rule(LogicalDataType.NVarChar, "VARCHAR({len})"), Rule(LogicalDataType.Guid, "UUID"), Rule(LogicalDataType.Json, "JSONB")
        ]),
        Create("MySQL 8.0 InnoDB 规范 (.xdb)", DatabaseDialectKind.MySql, [
            Rule(LogicalDataType.NVarChar, "VARCHAR({len})"), Rule(LogicalDataType.Guid, "CHAR(36)"), Rule(LogicalDataType.Json, "JSON")
        ]),
        Create("Oracle 19c/23ai 企业规范 (.xdb)", DatabaseDialectKind.Oracle, [
            Rule(LogicalDataType.NVarChar, "NVARCHAR2({len})"), Rule(LogicalDataType.BigInteger, "NUMBER(19)"), Rule(LogicalDataType.Boolean, "NUMBER(1)")
        ]),
        Create("IBM DB2 LUW 11.5 规范 (.xdb)", DatabaseDialectKind.Db2, [
            Rule(LogicalDataType.NVarChar, "VARGRAPHIC({len})"), Rule(LogicalDataType.DateTime, "TIMESTAMP")
        ]),
        Create("SAP HANA 2.0 ColumnStore (.xdb)", DatabaseDialectKind.SapHana, [
            Rule(LogicalDataType.NVarChar, "NVARCHAR({len})"), Rule(LogicalDataType.Decimal, "DECIMAL({p},{s})")
        ]),
        Create("SAP SQL Anywhere 17 (.xdb)", DatabaseDialectKind.SqlAnywhere, [
            Rule(LogicalDataType.NVarChar, "NVARCHAR({len})"), Rule(LogicalDataType.Guid, "UNIQUEIDENTIFIER")
        ]),
        Create("SQLite 3 嵌入式规范 (.xdb)", DatabaseDialectKind.Sqlite, [
            Rule(LogicalDataType.NVarChar, "TEXT"), Rule(LogicalDataType.Decimal, "NUMERIC")
        ]),
        Create("Snowflake Cloud DW (.xdb)", DatabaseDialectKind.PostgreSql, [
            Rule(LogicalDataType.VarChar, "VARCHAR({len})"), Rule(LogicalDataType.NVarChar, "VARCHAR({len})"),
            Rule(LogicalDataType.Decimal, "NUMBER({p},{s})"), Rule(LogicalDataType.Json, "VARIANT"),
            Rule(LogicalDataType.DateTime, "TIMESTAMP_NTZ"), Rule(LogicalDataType.Guid, "VARCHAR(36)")
        ]),
        Create("Google BigQuery (.xdb)", DatabaseDialectKind.PostgreSql, [
            Rule(LogicalDataType.BigInteger, "INT64"), Rule(LogicalDataType.Integer, "INT64"),
            Rule(LogicalDataType.VarChar, "STRING"), Rule(LogicalDataType.NVarChar, "STRING"),
            Rule(LogicalDataType.Decimal, "NUMERIC"), Rule(LogicalDataType.Boolean, "BOOL"),
            Rule(LogicalDataType.DateTime, "DATETIME"), Rule(LogicalDataType.Json, "JSON")
        ]),
        Create("Amazon Redshift (.xdb)", DatabaseDialectKind.PostgreSql, [
            Rule(LogicalDataType.NVarChar, "VARCHAR({len})"), Rule(LogicalDataType.Json, "SUPER"),
            Rule(LogicalDataType.DateTime, "TIMESTAMP"), Rule(LogicalDataType.Decimal, "DECIMAL({p},{s})")
        ]),
        Create("ClickHouse OLAP (.xdb)", DatabaseDialectKind.MySql, [
            Rule(LogicalDataType.BigInteger, "Int64"), Rule(LogicalDataType.Integer, "Int32"),
            Rule(LogicalDataType.VarChar, "String"), Rule(LogicalDataType.NVarChar, "String"),
            Rule(LogicalDataType.Decimal, "Decimal({p},{s})"), Rule(LogicalDataType.DateTime, "DateTime64(3)"),
            Rule(LogicalDataType.Guid, "UUID")
        ]),
        Create("MariaDB 11 Enterprise (.xdb)", DatabaseDialectKind.MySql, [
            Rule(LogicalDataType.Guid, "UUID"), Rule(LogicalDataType.Json, "LONGTEXT"), Rule(LogicalDataType.NVarChar, "VARCHAR({len})")
        ]),
        Create("Teradata Vantage (.xdb)", DatabaseDialectKind.Oracle, [
            Rule(LogicalDataType.VarChar, "VARCHAR({len}) CHARACTER SET UNICODE"),
            Rule(LogicalDataType.NVarChar, "VARCHAR({len}) CHARACTER SET UNICODE"),
            Rule(LogicalDataType.BigInteger, "BIGINT"), Rule(LogicalDataType.Decimal, "DECIMAL({p},{s})")
        ])
    ];

    /// <summary>创建单条预设配置实例。</summary>
    private static DbmsProfile Create(string name, DatabaseDialectKind dialect, List<DbmsTypeMappingRule> rules) => new()
    {
        Name = name,
        Dialect = dialect,
        TypeMappings = rules
    };

    /// <summary>创建单条逻辑到物理类型映射规则。</summary>
    private static DbmsTypeMappingRule Rule(LogicalDataType logical, string template) => new()
    {
        LogicalType = logical,
        PhysicalTypeTemplate = template
    };
}
