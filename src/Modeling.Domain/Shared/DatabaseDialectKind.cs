namespace Modeling.Domain.Shared;

/// <summary>
/// 表示模型面向的目标关系数据库方言类型。
/// </summary>
public enum DatabaseDialectKind
{
    /// <summary>
    /// Microsoft SQL Server 方言（首个核心验证方言）。
    /// </summary>
    SqlServer = 0,

    /// <summary>
    /// PostgreSQL 方言（第二方言，用于验证多方言扩展边界）。
    /// </summary>
    PostgreSql = 1,

    /// <summary>
    /// MySQL 方言（常见跨平台关系数据库方言）。
    /// </summary>
    MySql = 2,

    /// <summary>
    /// SAP SQL Anywhere 方言，支持 安装示例使用的 16 版定义。
    /// </summary>
    SqlAnywhere = 3,

    /// <summary>
    /// Oracle Database 方言（19c / 23ai，支持 VARCHAR2、NUMBER、SEQUENCE 与 TABLESPACE）。
    /// </summary>
    Oracle = 4,

    /// <summary>
    /// SQLite 3 轻量嵌入式数据库方言（支持 AUTOINCREMENT、CHECK 与过滤索引）。
    /// </summary>
    Sqlite = 5,

    /// <summary>
    /// IBM DB2 LUW 企业关系数据库方言。
    /// </summary>
    Db2 = 6,

    /// <summary>
    /// SAP HANA 列存数据库方言（支持 COLUMN TABLE 与 NVARCHAR）。
    /// </summary>
    SapHana = 7
}
