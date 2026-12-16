using Modeling.Domain.Shared;

namespace Modeling.Domain.Conceptual;

/// <summary>
/// 表示概念数据模型（CDM）中两个实体之间的语义关系，原生支持一对一、一对多与多对多（M:N）关系。
/// 正向转换为逻辑模型（LDM）时，多对多关系将自动拆解为中间关联实体。
/// </summary>
public sealed class ConceptualRelationship
{
    /// <summary>
    /// 初始化概念关系实例。
    /// </summary>
    public ConceptualRelationship()
    {
    }

    /// <summary>
    /// 获取或设置概念关系的全局稳定标识。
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
    /// 获取或设置实体一的稳定标识。
    /// </summary>
    public string EntityOneId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置实体二的稳定标识。
    /// </summary>
    public string EntityTwoId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置从实体一到实体二方向的基数约束（例如 <c>0..*</c>、<c>1..*</c>）。
    /// </summary>
    public CardinalityKind OneToTwoCardinality { get; set; } = CardinalityKind.ZeroOrMany;

    /// <summary>
    /// 获取或设置从实体二到实体一方向的基数约束（当两端均为多端时构成 M:N 多对多关系）。
    /// </summary>
    public CardinalityKind TwoToOneCardinality { get; set; } = CardinalityKind.ExactlyOne;

    /// <summary>
    /// 获取或设置实体一到实体二的角色名称。
    /// </summary>
    public string OneToTwoRole { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置实体二到实体一的角色名称。
    /// </summary>
    public string TwoToOneRole { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置是否为依赖标识关系。
    /// </summary>
    public bool IsDependent { get; set; }

    /// <summary>源文件 DependentRole，A 对应实体一，B 对应实体二。</summary>
    public string DependentRole { get; set; } = "B";

    /// <summary>
    /// 获取或设置该关系是否为多对多（M:N）关系。
    /// </summary>
    public bool IsManyToMany =>
        OneToTwoCardinality is CardinalityKind.ZeroOrMany or CardinalityKind.OneOrMany
        && TwoToOneCardinality is CardinalityKind.ZeroOrMany or CardinalityKind.OneOrMany;

    /// <summary>
    /// 获取或设置关系的业务注释说明。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置导入来源的原始 ObjectID。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 创建当前概念关系的深拷贝副本。
    /// </summary>
    /// <returns>独立概念关系副本。</returns>
    public ConceptualRelationship Clone()
    {
        return new ConceptualRelationship
        {
            Id = Id,
            DisplayName = DisplayName,
            Code = Code,
            EntityOneId = EntityOneId,
            EntityTwoId = EntityTwoId,
            OneToTwoCardinality = OneToTwoCardinality,
            TwoToOneCardinality = TwoToOneCardinality,
            OneToTwoRole = OneToTwoRole,
            TwoToOneRole = TwoToOneRole,
            IsDependent = IsDependent,
            DependentRole = DependentRole,
            Comment = Comment,
            SourceObjectId = SourceObjectId
        };
    }
}
