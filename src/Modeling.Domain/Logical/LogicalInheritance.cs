using Modeling.Domain.Shared;

namespace Modeling.Domain.Logical;

/// <summary>
/// 表示逻辑数据模型（LDM）中的实体继承关系，正向转换为物理模型时可展开为表继承结构。
/// </summary>
public sealed class LogicalInheritance
{
    /// <summary>
    /// 初始化逻辑实体继承实例。
    /// </summary>
    public LogicalInheritance()
    {
    }

    /// <summary>
    /// 获取或设置继承关系的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置继承关系名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置父逻辑实体的稳定标识。
    /// </summary>
    public string ParentEntityId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置子逻辑实体的稳定标识列表。
    /// </summary>
    public List<string> ChildEntityIds { get; set; } = [];

    /// <summary>每个子实体对应的原生继承分支标识，同一子实体可能有多条独立分支。</summary>
    public Dictionary<string, List<string>>? NativeChildLinkIds { get; set; }

    /// <summary>
    /// 获取或设置由 CDM 继承转换生成时的源对象标识。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 获取或设置向物理模型（PDM）转换时的继承生成策略（父子分表 / 仅生成子表 / 仅生成父表）。
    /// </summary>
    public InheritanceGenerationMode GenerationMode { get; set; } = InheritanceGenerationMode.GenerateParentAndChildren;

    /// <summary>子实体继承所有父属性，关闭时只继承主标识。</summary>
    public bool InheritAll { get; set; } = true;

    /// <summary>
    /// 创建当前逻辑继承对象的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public LogicalInheritance Clone()
    {
        return new LogicalInheritance
        {
            Id = Id,
            Name = Name,
            ParentEntityId = ParentEntityId,
            ChildEntityIds = [.. ChildEntityIds],
            NativeChildLinkIds = NativeChildLinkIds?.ToDictionary(p => p.Key, p => p.Value.ToList()),
            SourceObjectId = SourceObjectId,
            InheritAll = InheritAll,
            GenerationMode = GenerationMode
        };
    }
}
