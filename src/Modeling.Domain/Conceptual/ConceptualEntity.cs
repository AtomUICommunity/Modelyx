namespace Modeling.Domain.Conceptual;

/// <summary>
/// 表示概念数据模型（CDM）中的业务概念实体，通过 <see cref="ConceptualAttribute"/> 引用共享的 <see cref="DataItem"/>。
/// </summary>
public sealed class ConceptualEntity
{
    /// <summary>
    /// 初始化概念实体实例。
    /// </summary>
    public ConceptualEntity()
    {
    }

    /// <summary>
    /// 获取或设置概念实体的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置概念实体的中文业务显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置概念实体的编码标识符。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置概念实体的业务描述。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>是否为此实体生成物理表。关闭时仍可向继承体系提供属性。</summary>
    public bool Generated { get; set; } = true;

    /// <summary>
    /// 获取或设置该概念实体绑定的有序属性列表。
    /// </summary>
    public List<ConceptualAttribute> Attributes { get; set; } = [];

    /// <summary>
    /// 获取或设置导入来源（如 .cdm 文件）的原始 ObjectID。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 创建当前概念实体的深拷贝副本。
    /// </summary>
    /// <returns>包含独立属性列表的概念实体副本。</returns>
    public ConceptualEntity Clone()
    {
        return new ConceptualEntity
        {
            Id = Id,
            DisplayName = DisplayName,
            Code = Code,
            Comment = Comment,
            Generated = Generated,
            Attributes = Attributes.Select(a => a.Clone()).ToList(),
            SourceObjectId = SourceObjectId
        };
    }
}
