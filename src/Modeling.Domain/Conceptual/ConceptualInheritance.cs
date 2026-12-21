using Modeling.Domain.Shared;

namespace Modeling.Domain.Conceptual;

/// <summary>
/// 表示概念数据模型（CDM）中的实体继承（泛化/特化）关系，对应 中的 <c>Inheritance</c> 与 <c>InheritanceLink</c>。
/// </summary>
public sealed class ConceptualInheritance
{
    /// <summary>
    /// 初始化概念继承实例。
    /// </summary>
    public ConceptualInheritance()
    {
    }

    /// <summary>
    /// 获取或设置继承关系的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置继承名称（例如“客户类型继承”）。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置父类（超类型）概念实体的稳定标识。
    /// </summary>
    public string ParentEntityId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置子类（子类型）概念实体的稳定标识列表。
    /// </summary>
    public List<string> ChildEntityIds { get; set; } = [];

    /// <summary>每个子实体对应的原生继承分支标识，同一子实体可能有多条独立分支。</summary>
    public Dictionary<string, List<string>>? NativeChildLinkIds { get; set; }

    /// <summary>
    /// 获取或设置该继承是否为互斥继承（子类型之间不能重叠）。
    /// </summary>
    public bool IsMutuallyExclusive { get; set; } = true;

    /// <summary>
    /// 获取或设置该继承是否为完备继承（父类型实例必须归属某个子类型）。
    /// </summary>
    public bool IsComplete { get; set; }

    /// <summary>
    /// 获取或设置向物理模型（PDM）转换时的继承生成策略（父子分表 / 仅生成子表 / 仅生成父表）。
    /// </summary>
    public InheritanceGenerationMode GenerationMode { get; set; } = InheritanceGenerationMode.GenerateParentAndChildren;

    /// <summary>子实体继承所有父属性，关闭时只继承主标识。</summary>
    public bool InheritAll { get; set; } = true;

    /// <summary>
    /// 创建当前概念继承对象的深拷贝副本。
    /// </summary>
    /// <returns>独立继承副本。</returns>
    public ConceptualInheritance Clone()
    {
        return new ConceptualInheritance
        {
            Id = Id,
            Name = Name,
            ParentEntityId = ParentEntityId,
            ChildEntityIds = [.. ChildEntityIds],
            NativeChildLinkIds = NativeChildLinkIds?.ToDictionary(p => p.Key, p => p.Value.ToList()),
            IsMutuallyExclusive = IsMutuallyExclusive,
            IsComplete = IsComplete,
            InheritAll = InheritAll,
            GenerationMode = GenerationMode
        };
    }
}
