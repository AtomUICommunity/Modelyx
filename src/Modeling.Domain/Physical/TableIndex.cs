namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据表的物理索引定义，与主键/唯一键约束分离表示，支持唯一性与多列排序方向。
/// </summary>
public sealed class TableIndex
{
    /// <summary>
    /// 初始化物理索引定义实例。
    /// </summary>
    public TableIndex()
    {
    }

    /// <summary>
    /// 获取或设置物理索引的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>源模型中没有列定义的占位对象，补齐列后可正常生成。</summary>
    public bool IsSourcePlaceholder { get; set; }

    /// <summary>自动索引来源，用于再次转换时按外键更新，避免覆盖手工索引。</summary>
    public string? GeneratedForForeignKeyId { get; set; }

    /// <summary>PowerDesigner 为键约束维护的物理索引。</summary>
    public string? LinkedKeyId { get; set; }

    /// <summary>
    /// 获取或设置索引名称（例如 <c>IX_Orders_CustomerId_CreatedAt</c>）。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该物理索引是否为唯一索引（UNIQUE INDEX）。
    /// </summary>
    public bool IsUnique { get; set; }

    /// <summary>
    /// 获取或设置构成该索引的有序索引列定义集合。
    /// </summary>
    public List<IndexColumn> Columns { get; set; } = [];

    /// <summary>
    /// 获取或设置可选的过滤索引 WHERE 谓词表达式（如 <c>IsDeleted = 0</c>）。
    /// </summary>
    public string? FilterExpression { get; set; }

    /// <summary>
    /// 获取或设置该物理索引当前是否被标记为禁用。
    /// </summary>
    public bool IsDisabled { get; set; }

    /// <summary>
    /// 获取或设置可选的索引说明注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前物理索引定义的深拷贝副本。
    /// </summary>
    /// <returns>包含独立列集合的物理索引副本。</returns>
    public TableIndex Clone()
    {
        return new TableIndex
        {
            Id = Id,
            IsSourcePlaceholder = IsSourcePlaceholder,
            GeneratedForForeignKeyId = GeneratedForForeignKeyId,
            LinkedKeyId = LinkedKeyId,
            Name = Name,
            IsUnique = IsUnique,
            Columns = Columns.Select(column => column.Clone()).ToList(),
            FilterExpression = FilterExpression,
            IsDisabled = IsDisabled,
            Comment = Comment
        };
    }
}
