namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 提供 PostgreSQL 只读系统目录（<c>information_schema</c> 与 <c>pg_catalog</c>）逆向查询 SQL 模板集合。
/// </summary>
public static class PostgreSqlCatalogQueries
{
    /// <summary>获取只读物理表清单查询 SQL（支持可选 <c>@schemaFilter</c> 参数）。</summary>
    public const string TablesSql = """
        SELECT n.nspname AS schema_name,
               c.relname AS table_name,
               obj_description(c.oid, 'pg_class') AS table_comment
        FROM pg_catalog.pg_class c
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE c.relkind IN ('r', 'p')
          AND n.nspname NOT IN ('pg_catalog', 'information_schema')
          AND (@schemaFilter IS NULL OR n.nspname = @schemaFilter)
        ORDER BY n.nspname, c.relname;
        """;

    /// <summary>获取只读表列定义查询 SQL。</summary>
    public const string ColumnsSql = """
        SELECT c.table_schema,
               c.table_name,
               c.column_name,
               c.udt_name AS data_type,
               c.character_maximum_length,
               c.numeric_precision,
               c.numeric_scale,
               (c.is_nullable = 'YES') AS is_nullable,
               (c.is_identity = 'YES' OR COALESCE(c.column_default, '') LIKE 'nextval(%') AS is_identity,
               c.column_default,
               c.ordinal_position
        FROM information_schema.columns c
        WHERE c.table_schema NOT IN ('pg_catalog', 'information_schema')
          AND (@schemaFilter IS NULL OR c.table_schema = @schemaFilter)
        ORDER BY c.table_schema, c.table_name, c.ordinal_position;
        """;

    /// <summary>获取只读主键与唯一约束列成员查询 SQL。</summary>
    public const string KeysSql = """
        SELECT tc.table_schema,
               tc.table_name,
               tc.constraint_name,
               (tc.constraint_type = 'PRIMARY KEY') AS is_primary,
               kcu.column_name,
               kcu.ordinal_position
        FROM information_schema.table_constraints tc
        JOIN information_schema.key_column_usage kcu
          ON tc.constraint_name = kcu.constraint_name
         AND tc.table_schema = kcu.table_schema
         AND tc.table_name = kcu.table_name
        WHERE tc.constraint_type IN ('PRIMARY KEY', 'UNIQUE')
          AND tc.table_schema NOT IN ('pg_catalog', 'information_schema')
          AND (@schemaFilter IS NULL OR tc.table_schema = @schemaFilter)
        ORDER BY tc.table_schema, tc.table_name, tc.constraint_name, kcu.ordinal_position;
        """;

    /// <summary>获取只读物理索引列查询 SQL。</summary>
    public const string IndexesSql = """
        SELECT ns.nspname AS schema_name,
               t.relname AS table_name,
               i.relname AS index_name,
               ix.indisunique AS is_unique,
               a.attname AS column_name,
               false AS is_descending,
               k.ord AS ordinal_position
        FROM pg_catalog.pg_index ix
        JOIN pg_catalog.pg_class t ON t.oid = ix.indrelid
        JOIN pg_catalog.pg_class i ON i.oid = ix.indexrelid
        JOIN pg_catalog.pg_namespace ns ON ns.oid = t.relnamespace
        JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord) ON true
        JOIN pg_catalog.pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
        WHERE NOT ix.indisprimary
          AND ns.nspname NOT IN ('pg_catalog', 'information_schema')
          AND (@schemaFilter IS NULL OR ns.nspname = @schemaFilter)
        ORDER BY ns.nspname, t.relname, i.relname, k.ord;
        """;

    /// <summary>获取只读外键引用关系与列配对查询 SQL。</summary>
    public const string ForeignKeysSql = """
        SELECT tc.constraint_name,
               tc.table_schema AS child_schema,
               tc.table_name AS child_table,
               kcu.column_name AS child_column,
               ccu.table_schema AS parent_schema,
               ccu.table_name AS parent_table,
               ccu.column_name AS parent_column,
               rc.update_rule,
               rc.delete_rule,
               kcu.ordinal_position
        FROM information_schema.table_constraints tc
        JOIN information_schema.key_column_usage kcu
          ON tc.constraint_name = kcu.constraint_name AND tc.table_schema = kcu.table_schema
         AND tc.table_name = kcu.table_name
        JOIN information_schema.referential_constraints rc
          ON tc.constraint_name = rc.constraint_name AND tc.table_schema = rc.constraint_schema
        JOIN information_schema.key_column_usage ccu
          ON rc.unique_constraint_name = ccu.constraint_name AND rc.unique_constraint_schema = ccu.constraint_schema
         AND ccu.ordinal_position = kcu.position_in_unique_constraint
        WHERE tc.constraint_type = 'FOREIGN KEY'
          AND (@schemaFilter IS NULL OR tc.table_schema = @schemaFilter)
        ORDER BY tc.constraint_name, kcu.ordinal_position;
        """;
}
