namespace Modeling.Domain.Shared;

/// <summary>物理模型新建及切换 DBMS 时采用的默认版本与隐式表架构。</summary>
public static class DatabaseDialectDefaults
{
    /// <summary>尚未记录模型目标版本时，选择对应数据库的默认版本。</summary>
    public static string Version(DatabaseDialectKind dialect) => dialect switch
    {
        DatabaseDialectKind.SqlServer => "2022",
        DatabaseDialectKind.PostgreSql or DatabaseDialectKind.SqlAnywhere => "16",
        DatabaseDialectKind.MySql => "8.0",
        DatabaseDialectKind.Oracle => "19c",
        DatabaseDialectKind.Sqlite => "3",
        DatabaseDialectKind.Db2 => "11.5",
        DatabaseDialectKind.SapHana => "2.0",
        _ => throw new ArgumentOutOfRangeException(nameof(dialect))
    };

    /// <summary>SQL Server 与 PostgreSQL 有约定的默认架构，其余目标使用当前连接的默认所有者。</summary>
    public static string Schema(DatabaseDialectKind dialect) => dialect switch
    {
        DatabaseDialectKind.SqlServer => "dbo",
        DatabaseDialectKind.PostgreSql => "public",
        _ => string.Empty
    };
}
