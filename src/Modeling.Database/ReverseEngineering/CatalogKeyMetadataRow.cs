namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 表示从关系型数据库系统目录读取的主键或唯一约束列成员元数据行。
/// </summary>
/// <param name="Schema">架构名称。</param>
/// <param name="TableName">表名称。</param>
/// <param name="ConstraintName">键约束名称。</param>
/// <param name="IsPrimary">是否为主键约束。</param>
/// <param name="ColumnName">键包含的列名。</param>
/// <param name="OrdinalPosition">列在键中的顺序位置。</param>
public sealed record CatalogKeyMetadataRow(
    string Schema,
    string TableName,
    string ConstraintName,
    bool IsPrimary,
    string ColumnName,
    int OrdinalPosition);
