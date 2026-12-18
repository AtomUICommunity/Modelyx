namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据模型中的表对象，聚合架构名、有序列、候选键约束及独立物理索引。
/// </summary>
public sealed class Table
{
    /// <summary>
    /// 初始化物理表对象实例。
    /// </summary>
    public Table()
    {
    }

    /// <summary>
    /// 获取或设置表的全局稳定标识，重命名表名或架构时该标识保持不变。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>源模型中没有列定义的占位对象，补齐列后可正常生成。</summary>
    public bool IsSourcePlaceholder { get; set; }

    /// <summary>
    /// 获取或设置表所属数据库架构名称（如 SQL Server 的 <c>dbo</c> 或 PostgreSQL 的 <c>public</c>）。
    /// </summary>
    public string Schema { get; set; } = "dbo";

    /// <summary>区分随目标数据库切换的默认架构与用户指定的所有者。旧模型根据原架构推断。</summary>
    public bool? UsesDefaultSchema { get; set; }


    /// <summary>
    /// 获取或设置面向业务人员的显示名称，可与数据库物理标识符独立修改。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置用于 SQL 生成与数据库映射的物理表标识符（Code）。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置表的业务描述注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置表内有序列集合，列顺序将直接用于 DDL 输出与界面展示。
    /// </summary>
    public List<Column> Columns { get; set; } = [];

    /// <summary>
    /// 获取或设置表上的候选键约束集合（包含主键约束与唯一约束）。
    /// </summary>
    public List<TableKey> Keys { get; set; } = [];

    /// <summary>
    /// 获取或设置表上的物理索引集合。
    /// </summary>
    public List<TableIndex> Indexes { get; set; } = [];

    /// <summary>
    /// 获取或设置表级检查约束集合（CHECK Constraint）。
    /// </summary>
    public List<CheckConstraint> CheckConstraints { get; set; } = [];

    /// <summary>
    /// 获取或设置表所属模型包路径（例如 <c>核心交易</c> 或 <c>主数据/客户</c>，用于对象树按包分组展示）。
    /// </summary>
    public string? PackageName { get; set; }

    /// <summary>表所属原生物理包的标识，同名包可以独立定位。</summary>
    public string? PackageId { get; set; }

    /// <summary>响应属性编辑或脚本改包，将表移到指定路径。未变更时保留原生标识以区别同名包。</summary>
    public void AssignPackagePath(string? path)
    {
        string? normalized = string.IsNullOrWhiteSpace(path) ? null : path.Trim();
        if (string.Equals(PackageName, normalized, StringComparison.Ordinal)) return;
        PackageName = normalized;
        PackageId = null;
    }

    /// <summary>
    /// 获取或设置可选物理表空间名称（用于 Oracle/PostgreSQL/DB2 DDL 生成）。
    /// </summary>
    public string? Tablespace { get; set; }

    /// <summary>
    /// 获取或设置可选表分区子句（例如 <c>PARTITION BY RANGE (CreatedAt)</c>）。
    /// </summary>
    public string? PartitionClause { get; set; }

    /// <summary>
    /// 获取或设置表由逻辑实体转换或外部导入时的原始对象标识，用于血缘追溯。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 获取该表当前的主键约束；若尚未定义主键则返回 <c>null</c>。
    /// </summary>
    /// <returns>标记为主键的 <see cref="TableKey"/>，不存在时返回 <c>null</c>。</returns>
    public TableKey? GetPrimaryKey()
    {
        return Keys.FirstOrDefault(key => key.IsPrimary);
    }

    /// <summary>
    /// 判断指定列是否属于当前表的主键列。
    /// </summary>
    /// <param name="columnId">待检查的列稳定标识。</param>
    /// <returns>若该列包含在主键列集合中则返回 <c>true</c>，否则返回 <c>false</c>。</returns>
    public bool IsPrimaryKeyColumn(string columnId)
    {
        TableKey? primaryKey = GetPrimaryKey();
        return primaryKey is not null && primaryKey.ColumnIds.Contains(columnId);
    }

    /// <summary>
    /// 根据稳定标识查找表内列定义。
    /// </summary>
    /// <param name="columnId">目标列稳定标识。</param>
    /// <returns>匹配到的列定义，未找到时返回 <c>null</c>。</returns>
    public Column? FindColumn(string columnId)
    {
        return Columns.FirstOrDefault(column => string.Equals(column.Id, columnId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 获取规范化的架构限定表名（例如 <c>dbo.Orders</c>），若架构为空则仅返回表标识符。
    /// </summary>
    /// <returns>带架构前缀的限定标识符字符串。</returns>
    public string GetQualifiedCode()
    {
        return string.IsNullOrWhiteSpace(Schema) ? Code : $"{Schema}.{Code}";
    }

    /// <summary>
    /// 创建当前物理表及其全部列、键与索引的深拷贝副本。
    /// </summary>
    /// <returns>与当前表数据等价的独立深拷贝实例。</returns>
    public Table Clone()
    {
        return new Table
        {
            Id = Id,
            IsSourcePlaceholder = IsSourcePlaceholder,
            Schema = Schema,
            UsesDefaultSchema = UsesDefaultSchema,
            DisplayName = DisplayName,
            Code = Code,
            Comment = Comment,
            Columns = Columns.Select(column => column.Clone()).ToList(),
            Keys = Keys.Select(key => key.Clone()).ToList(),
            Indexes = Indexes.Select(index => index.Clone()).ToList(),
            CheckConstraints = CheckConstraints.Select(ck => ck.Clone()).ToList(),
            PackageName = PackageName,
            PackageId = PackageId,
            Tablespace = Tablespace,
            PartitionClause = PartitionClause,
            SourceObjectId = SourceObjectId
        };
    }
}
