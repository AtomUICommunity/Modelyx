namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 表示从关系型数据库系统目录读取的物理索引列元数据行。
/// </summary>
/// <param name="Schema">架构名称。</param>
/// <param name="TableName">表名称。</param>
/// <param name="IndexName">索引名称。</param>
/// <param name="IsUnique">是否为唯一索引。</param>
/// <param name="ColumnName">索引列名。</param>
/// <param name="IsDescending">是否降序排列。</param>
/// <param name="OrdinalPosition">列在索引中的顺序位置。</param>
public sealed record CatalogIndexMetadataRow(
    string Schema,
    string TableName,
    string IndexName,
    bool IsUnique,
    string ColumnName,
    bool IsDescending,
    int OrdinalPosition);
