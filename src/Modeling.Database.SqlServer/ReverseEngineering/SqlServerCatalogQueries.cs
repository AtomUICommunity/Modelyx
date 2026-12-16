namespace Modeling.Database.SqlServer.ReverseEngineering;

/// <summary>
/// 定义只读取 SQL Server 系统目录的批次，按结果集拆分表列、键索引和关系。
/// </summary>
internal static class SqlServerCatalogQueries
{
    /// <summary>
    /// 按可选架构参数扫描用户表的可见目录，保持列、索引键和外键配对的原始次序。
    /// </summary>
    public const string ReadCatalog = """
        SELECT t.object_id, s.name, t.name, CONVERT(nvarchar(4000), ep.value)
        FROM sys.tables AS t
        INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        LEFT JOIN sys.extended_properties AS ep ON ep.class = 1 AND ep.major_id = t.object_id
            AND ep.minor_id = 0 AND ep.name = N'MS_Description'
        WHERE t.is_ms_shipped = 0 AND (@schema IS NULL OR s.name = @schema)
        ORDER BY s.name, t.name, t.object_id;

        SELECT t.object_id, c.column_id, c.name, typ.name, SCHEMA_NAME(typ.schema_id),
               COALESCE(base_type.name, typ.name), CONVERT(int, c.max_length),
               CONVERT(int, c.precision), CONVERT(int, c.scale),
               c.is_nullable, c.is_identity, c.is_computed, dc.definition,
               CONVERT(nvarchar(4000), ep.value), CONVERT(nvarchar(100), ic.seed_value),
               CONVERT(nvarchar(100), ic.increment_value), typ.is_user_defined
        FROM sys.tables AS t
        INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        INNER JOIN sys.columns AS c ON c.object_id = t.object_id
        INNER JOIN sys.types AS typ ON typ.user_type_id = c.user_type_id
        LEFT JOIN sys.types AS base_type ON base_type.user_type_id = c.system_type_id
        LEFT JOIN sys.default_constraints AS dc ON dc.object_id = c.default_object_id
        LEFT JOIN sys.identity_columns AS ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
        LEFT JOIN sys.extended_properties AS ep ON ep.class = 1 AND ep.major_id = c.object_id
            AND ep.minor_id = c.column_id AND ep.name = N'MS_Description'
        WHERE t.is_ms_shipped = 0 AND (@schema IS NULL OR s.name = @schema)
        ORDER BY t.object_id, c.column_id;

        SELECT t.object_id, i.index_id, i.name, CONVERT(int, i.type), i.is_unique,
               i.is_primary_key, i.is_unique_constraint, i.has_filter, i.is_disabled,
               ix.column_id, CONVERT(int, ix.key_ordinal), ix.is_descending_key, ix.is_included_column
        FROM sys.tables AS t
        INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        INNER JOIN sys.indexes AS i ON i.object_id = t.object_id AND i.index_id > 0
        LEFT JOIN sys.index_columns AS ix ON ix.object_id = i.object_id AND ix.index_id = i.index_id
        WHERE t.is_ms_shipped = 0 AND (@schema IS NULL OR s.name = @schema)
            AND i.name IS NOT NULL AND i.is_hypothetical = 0
        ORDER BY t.object_id, i.index_id, ix.key_ordinal, ix.index_column_id;

        SELECT fk.object_id, fk.name, fk.parent_object_id, fk.referenced_object_id, fk.key_index_id,
               CONVERT(int, fk.update_referential_action), CONVERT(int, fk.delete_referential_action),
               fc.parent_column_id, fc.referenced_column_id, fk.is_disabled, fk.is_not_trusted
        FROM sys.foreign_keys AS fk
        INNER JOIN sys.tables AS child_table ON child_table.object_id = fk.parent_object_id
        INNER JOIN sys.schemas AS s ON s.schema_id = child_table.schema_id
        INNER JOIN sys.foreign_key_columns AS fc ON fc.constraint_object_id = fk.object_id
        WHERE child_table.is_ms_shipped = 0 AND (@schema IS NULL OR s.name = @schema)
        ORDER BY fk.object_id, fc.constraint_column_id;
        """;
}
