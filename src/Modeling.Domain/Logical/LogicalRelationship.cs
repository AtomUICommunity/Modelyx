using Modeling.Domain.Shared;

namespace Modeling.Domain.Logical;

/// <summary>
/// 表示逻辑数据模型中两个业务实体之间的关系（支持一对一、一对多与依赖标识关系）。
/// </summary>
public sealed class LogicalRelationship
{
    /// <summary>
    /// 初始化逻辑关系实例。
    /// </summary>
    public LogicalRelationship()
    {
    }

    /// <summary>
    /// 获取或设置逻辑关系的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置关系的显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置关系的编码名称。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置父实体的稳定标识（主键迁移源端）。
    /// </summary>
    public string ParentEntityId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置子实体的稳定标识（外键迁移目标端）。
    /// </summary>
    public string ChildEntityId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置父端基数约束。
    /// </summary>
    public CardinalityKind ParentCardinality { get; set; } = CardinalityKind.ExactlyOne;

    /// <summary>
    /// 获取或设置子端基数约束。
    /// </summary>
    public CardinalityKind ChildCardinality { get; set; } = CardinalityKind.ZeroOrMany;

    /// <summary>
    /// 获取或设置是否为标识依赖关系（转换为物理表时迁移列将并入子表主键）。
    /// </summary>
    public bool IsIdentifying { get; set; }

    /// <summary>在源文件关系中，父实体是否对应 Entity1（Object2），用来保留非标识关系的原始方向。</summary>
    public bool ParentIsEntityOne { get; set; } = true;
    /// <summary>父实体至子实体的角色名。</summary>
    public string ParentToChildRole { get; set; } = "";
    /// <summary>子实体至父实体的角色名。</summary>
    public string ChildToParentRole { get; set; } = "";

    /// <summary>
    /// 获取或设置关系的业务注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置由概念关系（CDM）转换或 .ldm 文件导入时的源对象稳定标识。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 创建当前逻辑关系的深拷贝副本。
    /// </summary>
    /// <returns>与当前实例一致的独立逻辑关系副本。</returns>
    public LogicalRelationship Clone()
    {
        return new LogicalRelationship
        {
            Id = Id,
            DisplayName = DisplayName,
            Code = Code,
            ParentEntityId = ParentEntityId,
            ChildEntityId = ChildEntityId,
            ParentCardinality = ParentCardinality,
            ChildCardinality = ChildCardinality,
            IsIdentifying = IsIdentifying,
            ParentIsEntityOne = ParentIsEntityOne,
            ParentToChildRole = ParentToChildRole,
            ChildToParentRole = ChildToParentRole,
            Comment = Comment,
            SourceObjectId = SourceObjectId
        };
    }
}
