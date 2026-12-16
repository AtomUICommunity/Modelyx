namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 表示从关系型数据库系统目录读取的外键约束列配对元数据行。
/// </summary>
/// <param name="ConstraintName">外键约束名。</param>
/// <param name="ChildSchema">子表架构名。</param>
/// <param name="ChildTable">子表名称。</param>
/// <param name="ChildColumn">子表列名。</param>
/// <param name="ParentSchema">父表架构名。</param>
/// <param name="ParentTable">父表名称。</param>
/// <param name="ParentColumn">父表列名。</param>
/// <param name="UpdateRule">ON UPDATE 规则文本。</param>
/// <param name="DeleteRule">ON DELETE 规则文本。</param>
/// <param name="OrdinalPosition">列配对在复合外键中的序号。</param>
public sealed record CatalogForeignKeyMetadataRow(
    string ConstraintName,
    string ChildSchema,
    string ChildTable,
    string ChildColumn,
    string ParentSchema,
    string ParentTable,
    string ParentColumn,
    string? UpdateRule,
    string? DeleteRule,
    int OrdinalPosition);
