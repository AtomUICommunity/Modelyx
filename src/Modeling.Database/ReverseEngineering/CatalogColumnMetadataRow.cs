namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 表示从关系型数据库系统目录读取的单列物理元数据行。
/// </summary>
/// <param name="Schema">架构名称。</param>
/// <param name="TableName">表名称。</param>
/// <param name="ColumnName">列名称。</param>
/// <param name="DataType">数据库原生类型名。</param>
/// <param name="MaxLength">字符或二进制最大长度。</param>
/// <param name="Precision">数值总精度。</param>
/// <param name="Scale">小数位数。</param>
/// <param name="IsNullable">是否允许为空。</param>
/// <param name="IsIdentity">是否自增或序列默认列。</param>
/// <param name="DefaultValue">默认值表达式。</param>
/// <param name="OrdinalPosition">列序号（从 1 开始）。</param>
/// <param name="Comment">可选列注释。</param>
public sealed record CatalogColumnMetadataRow(
    string Schema,
    string TableName,
    string ColumnName,
    string DataType,
    int? MaxLength,
    int? Precision,
    int? Scale,
    bool IsNullable,
    bool IsIdentity,
    string? DefaultValue,
    int OrdinalPosition,
    string? Comment = null);
