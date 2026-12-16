namespace Modeling.Domain.Conceptual;

/// <summary>
/// 表示概念实体对某个 <see cref="DataItem"/> 的属性绑定，支持独立配置是否必填及是否为主标识属性。
/// </summary>
public sealed class ConceptualAttribute
{
    /// <summary>
    /// 初始化概念实体属性绑定。
    /// </summary>
    public ConceptualAttribute()
    {
    }

    /// <summary>
    /// 获取或设置实体属性绑定的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置所引用的 <see cref="DataItem"/> 稳定标识。
    /// </summary>
    public string DataItemId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该属性在当前实体中是否为必填项（Mandatory）。
    /// </summary>
    public bool IsMandatory { get; set; }

    /// <summary>
    /// 获取或设置该属性是否参与实体的主标识符（Primary Identifier）。
    /// </summary>
    public bool IsPrimaryIdentifier { get; set; }

    /// <summary>
    /// 创建当前概念属性绑定的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public ConceptualAttribute Clone()
    {
        return new ConceptualAttribute
        {
            Id = Id,
            DataItemId = DataItemId,
            IsMandatory = IsMandatory,
            IsPrimaryIdentifier = IsPrimaryIdentifier
        };
    }
}
