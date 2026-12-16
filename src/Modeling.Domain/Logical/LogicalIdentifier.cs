namespace Modeling.Domain.Logical;

/// <summary>
/// 表示逻辑实体的标识符（主标识符或备用业务唯一标识符），转换为物理模型时对应主键或唯一约束。
/// </summary>
public sealed class LogicalIdentifier
{
    /// <summary>
    /// 初始化逻辑标识符实例。
    /// </summary>
    public LogicalIdentifier()
    {
    }

    /// <summary>
    /// 获取或设置逻辑标识符的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置标识符名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该标识符是否为主标识符。
    /// </summary>
    public bool IsPrimary { get; set; }

    /// <summary>
    /// 获取或设置构成该标识符的有序逻辑属性标识列表。
    /// </summary>
    public List<string> AttributeIds { get; set; } = [];

    /// <summary>
    /// 创建当前逻辑标识符的深拷贝副本。
    /// </summary>
    /// <returns>包含独立属性标识集合的副本。</returns>
    public LogicalIdentifier Clone()
    {
        return new LogicalIdentifier
        {
            Id = Id,
            Name = Name,
            IsPrimary = IsPrimary,
            AttributeIds = [.. AttributeIds]
        };
    }
}
