namespace Modeling.Domain.EnterpriseArchitecture;

/// <summary>
/// 表示企业架构模型（EAM）中的单个架构组件节点（业务能力、应用系统、数据存储或技术节点）。
/// </summary>
public sealed class EamNode
{
    /// <summary>初始化企业架构节点实例。</summary>
    public EamNode()
    {
    }

    /// <summary>获取或设置架构节点的全局稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置架构组件名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>获取或设置架构组件编码。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>获取或设置所属企业架构分层。</summary>
    public EamLayerKind Layer { get; set; } = EamLayerKind.Application;

    /// <summary>获取或设置构造型标签（如“微服务”、“关系数据库”、“网关”）。</summary>
    public string Stereotype { get; set; } = "系统";

    /// <summary>获取或设置架构职责说明。</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>源文件架构对象类别，例如 OrganizationUnit、ProcessGroup 或 HardwareServer。</summary>
    public string? NativeType { get; set; }

    /// <summary>包、上级组织、能力、系统等拥有者的标识。</summary>
    public string? OwnerId { get; set; }

    /// <summary>人员的直接经理，在源文件中独立于模型归属。</summary>
    public string? ManagerId { get; set; }

    /// <summary>人员所属的组织单元。</summary>
    public string? OrganizationUnitId { get; set; }

    /// <summary>
    /// 创建当前企业架构节点的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public EamNode Clone()
    {
        return new EamNode
        {
            Id = Id,
            Name = Name,
            Code = Code,
            Layer = Layer,
            NativeType = NativeType,
            OwnerId = OwnerId,
            ManagerId = ManagerId,
            OrganizationUnitId = OrganizationUnitId,
            Stereotype = Stereotype,
            Description = Description
        };
    }
}
