namespace Modeling.Domain.EnterpriseArchitecture;

/// <summary>
/// 表示企业架构模型（EAM）中两个架构节点之间的关联关系。
/// </summary>
public sealed class EamLink
{
    /// <summary>
    /// 关联唯一标识。
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 关联名称或说明标签。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 关联类型（例如 Supports、Realizes、Uses、Hosts）。
    /// </summary>
    public string LinkType { get; set; } = "Supports";

    /// <summary>原生连接元类。职责、影响和达成关系用拥有者充当第一个端点。</summary>
    public string? NativeType { get; set; }

    /// <summary>源文件连接代码。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 源架构节点标识。
    /// </summary>
    public string SourceNodeId { get; set; } = string.Empty;

    /// <summary>
    /// 目标架构节点标识。
    /// </summary>
    public string TargetNodeId { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前企业架构关联的深拷贝。
    /// </summary>
    /// <returns>新的 <see cref="EamLink"/> 实例。</returns>
    public EamLink Clone()
    {
        return new EamLink
        {
            Id = Id,
            Name = Name,
            LinkType = LinkType,
            NativeType = NativeType,
            Code = Code,
            SourceNodeId = SourceNodeId,
            TargetNodeId = TargetNodeId
        };
    }
}
