namespace Modeling.Domain.ObjectOriented;

/// <summary>
/// 表示 UML 分类器中的字段或属性成员。
/// </summary>
public sealed class OomAttribute
{
    /// <summary>
    /// 初始化 UML 属性成员实例。
    /// </summary>
    public OomAttribute()
    {
    }

    /// <summary>
    /// 获取或设置属性成员的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置属性或字段名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置属性类型名称（如 <c>long</c>、<c>string</c>、<c>decimal</c>、<c>List&lt;OrderItem&gt;</c>）。
    /// </summary>
    public string DataType { get; set; } = "string";

    /// <summary>
    /// 获取或设置成员访问可见性。
    /// </summary>
    public OomVisibility Visibility { get; set; } = OomVisibility.Public;

    /// <summary>
    /// 获取或设置是否为静态成员。
    /// </summary>
    public bool IsStatic { get; set; }

    /// <summary>
    /// 获取或设置可选默认值表达式。
    /// </summary>
    public string? DefaultValue { get; set; }

    /// <summary>
    /// 获取或设置属性注释说明。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前 UML 属性成员的深拷贝副本。
    /// </summary>
    /// <returns>独立属性副本。</returns>
    public OomAttribute Clone()
    {
        return new OomAttribute
        {
            Id = Id,
            Name = Name,
            DataType = DataType,
            Visibility = Visibility,
            IsStatic = IsStatic,
            DefaultValue = DefaultValue,
            Comment = Comment
        };
    }
}
