namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 提供 MySQL / MariaDB 只读系统目录（<c>information_schema</c>）逆向查询 SQL 模板集合。
/// </summary>
public static class MySqlCatalogQueries
{
    /// <summary>获取只读物理表清单查询 SQL（支持可选 <c>@schemaFilter</c> 参数）。</summary>
    public const string TablesSql = """
        SELECT TABLE_SCHEMA,
               TABLE_NAME,
               TABLE_COMMENT
        FROM information_schema.TABLES
        WHERE TABLE_TYPE = 'BASE TABLE'
          AND TABLE_SCHEMA = COALESCE(@schemaFilter, DATABASE())
        ORDER BY TABLE_SCHEMA, TABLE_NAME;
        """;

    /// <summary>获取只读表列定义查询 SQL。</summary>
    public const string ColumnsSql = """
        SELECT TABLE_SCHEMA,
               TABLE_NAME,
               COLUMN_NAME,
               DATA_TYPE,
               CHARACTER_MAXIMUM_LENGTH,
               NUMERIC_PRECISION,
               NUMERIC_SCALE,
               (IS_NULLABLE = 'YES') AS IS_NULLABLE,
               (EXTRA LIKE '%auto_increment%') AS IS_IDENTITY,
               COLUMN_DEFAULT,
               ORDINAL_POSITION,
               COLUMN_COMMENT
        FROM information_schema.COLUMNS
        WHERE TABLE_SCHEMA = COALESCE(@schemaFilter, DATABASE())
        ORDER BY TABLE_SCHEMA, TABLE_NAME, ORDINAL_POSITION;
        """;

    /// <summary>获取只读主键与唯一约束列成员查询 SQL。</summary>
    public const string KeysSql = """
        SELECT tc.TABLE_SCHEMA,
               tc.TABLE_NAME,
               tc.CONSTRAINT_NAME,
               (tc.CONSTRAINT_TYPE = 'PRIMARY KEY') AS IS_PRIMARY,
               kcu.COLUMN_NAME,
               kcu.ORDINAL_POSITION
        FROM information_schema.TABLE_CONSTRAINTS tc
        JOIN information_schema.KEY_COLUMN_USAGE kcu
          ON tc.CONSTRAINT_SCHEMA = kcu.CONSTRAINT_SCHEMA
         AND tc.TABLE_NAME = kcu.TABLE_NAME
         AND tc.CONSTRAINT_NAME = kcu.CONSTRAINT_NAME
        WHERE tc.CONSTRAINT_TYPE IN ('PRIMARY KEY', 'UNIQUE')
          AND tc.TABLE_SCHEMA = COALESCE(@schemaFilter, DATABASE())
        ORDER BY tc.TABLE_SCHEMA, tc.TABLE_NAME, tc.CONSTRAINT_NAME, kcu.ORDINAL_POSITION;
        """;

    /// <summary>获取只读物理索引列查询 SQL。</summary>
    public const string IndexesSql = """
        SELECT TABLE_SCHEMA,
               TABLE_NAME,
               INDEX_NAME,
               (NON_UNIQUE = 0) AS IS_UNIQUE,
               COLUMN_NAME,
               (COLLATION = 'D') AS IS_DESCENDING,
               SEQ_IN_INDEX AS ORDINAL_POSITION
        FROM information_schema.STATISTICS
        WHERE INDEX_NAME <> 'PRIMARY'
          AND TABLE_SCHEMA = COALESCE(@schemaFilter, DATABASE())
        ORDER BY TABLE_SCHEMA, TABLE_NAME, INDEX_NAME, SEQ_IN_INDEX;
        """;

    /// <summary>获取只读外键引用关系与列配对查询 SQL。</summary>
    public const string ForeignKeysSql = """
        SELECT kcu.CONSTRAINT_NAME,
               kcu.TABLE_SCHEMA AS CHILD_SCHEMA,
               kcu.TABLE_NAME AS CHILD_TABLE,
               kcu.COLUMN_NAME AS CHILD_COLUMN,
               kcu.REFERENCED_TABLE_SCHEMA AS PARENT_SCHEMA,
               kcu.REFERENCED_TABLE_NAME AS PARENT_TABLE,
               kcu.REFERENCED_COLUMN_NAME AS PARENT_COLUMN,
               rc.UPDATE_RULE,
               rc.DELETE_RULE,
               kcu.ORDINAL_POSITION
        FROM information_schema.KEY_COLUMN_USAGE kcu
        JOIN information_schema.REFERENTIAL_CONSTRAINTS rc
          ON kcu.CONSTRAINT_SCHEMA = rc.CONSTRAINT_SCHEMA
         AND kcu.CONSTRAINT_NAME = rc.CONSTRAINT_NAME
         AND kcu.TABLE_NAME = rc.TABLE_NAME
        WHERE kcu.REFERENCED_TABLE_NAME IS NOT NULL
          AND kcu.TABLE_SCHEMA = COALESCE(@schemaFilter, DATABASE())
        ORDER BY kcu.CONSTRAINT_NAME, kcu.ORDINAL_POSITION;
        """;
}
