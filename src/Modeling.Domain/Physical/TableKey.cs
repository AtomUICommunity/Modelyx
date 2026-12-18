namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理表的候选键约束（主键或唯一约束），与物理索引独立建模，维护有序列引用列表。
/// </summary>
public sealed class TableKey
{
    /// <summary>
    /// 初始化表键约束实例。
    /// </summary>
    public TableKey()
    {
    }

    /// <summary>
    /// 获取或设置键约束的全局稳定标识，供外键目标键引用使用。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>源模型中没有列定义的占位对象，补齐列后可正常生成。</summary>
    public bool IsSourcePlaceholder { get; set; }

    /// <summary>
    /// 获取或设置键约束名称（例如 <c>PK_Orders</c> 或 <c>UQ_Users_Email</c>）。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该键是否为主键约束（<c>false</c> 表示唯一约束 UNIQUE）。
    /// </summary>
    public bool IsPrimary { get; set; }

    /// <summary>
    /// 获取或设置构成该键的有序列稳定标识列表，复合键严格保留此列表顺序。
    /// </summary>
    public List<string> ColumnIds { get; set; } = [];

    /// <summary>
    /// 获取或设置导入或逻辑转换时的原始来源对象标识。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 创建当前表键约束的深拷贝副本。
    /// </summary>
    /// <returns>包含独立列标识列表的键约束副本。</returns>
    public TableKey Clone()
    {
        return new TableKey
        {
            Id = Id,
            IsSourcePlaceholder = IsSourcePlaceholder,
            Name = Name,
            IsPrimary = IsPrimary,
            ColumnIds = [.. ColumnIds],
            SourceObjectId = SourceObjectId
        };
    }
}
