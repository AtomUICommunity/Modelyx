namespace Modeling.Domain.ObjectOriented;

/// <summary>
/// 表示面向对象模型（OOM / UML 类图）中两个分类器之间的关系（继承、实现、关联、聚合、组合、依赖）。
/// </summary>
public sealed class OomRelationship
{
    /// <summary>
    /// 初始化 UML 分类器关系实例。
    /// </summary>
    public OomRelationship()
    {
    }

    /// <summary>
    /// 获取或设置关系的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置关系标签名称（例如 <c>Items</c>、<c>implements</c>）。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置关系起点分类器稳定标识（例如子类或拥有者类）。
    /// </summary>
    public string SourceClassifierId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置关系终点分类器稳定标识（例如父类、接口或被引用类）。
    /// </summary>
    public string TargetClassifierId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 UML 关系类型。
    /// </summary>
    public OomRelationKind Kind { get; set; } = OomRelationKind.Association;

    /// <summary>模型关系代码。</summary>
    public string? Code { get; set; }
    /// <summary>源文件关系所属模型包标识。</summary>
    public string? PackageId { get; set; }

    /// <summary>
    /// 获取或设置起点端多重性文本（如 <c>1</c>、<c>0..*</c>）。
    /// </summary>
    public string SourceMultiplicity { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置终点端多重性文本（如 <c>1</c>、<c>0..*</c>）。
    /// </summary>
    public string TargetMultiplicity { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前 UML 关系的深拷贝副本。
    /// </summary>
    /// <returns>独立关系副本。</returns>
    public OomRelationship Clone()
    {
        return new OomRelationship
        {
            Id = Id,
            Name = Name,
            SourceClassifierId = SourceClassifierId,
            TargetClassifierId = TargetClassifierId,
            Kind = Kind,
            Code = Code,
            PackageId = PackageId,
            SourceMultiplicity = SourceMultiplicity,
            TargetMultiplicity = TargetMultiplicity
        };
    }
}
