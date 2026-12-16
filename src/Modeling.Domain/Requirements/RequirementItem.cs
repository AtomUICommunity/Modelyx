namespace Modeling.Domain.Requirements;

/// <summary>
/// 表示需求管理模型（RQM）中的单条业务/技术需求条目，支持与 CDM/PDM/BPM/OOM 任意模型对象建立追溯矩阵。
/// </summary>
public sealed class RequirementItem
{
    /// <summary>初始化需求条目实例。</summary>
    public RequirementItem()
    {
    }

    /// <summary>获取或设置需求全局稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置需求编号（例如 <c>REQ-001</c>）。</summary>
    public string Code { get; set; } = "REQ-001";

    /// <summary>获取或设置需求标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>获取或设置详细验收说明。</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>获取或设置优先级（高 / 中 / 低）。</summary>
    public string Priority { get; set; } = "高";

    /// <summary>获取或设置需求生命周期状态（草稿 / 已评审 / 已实现 / 已验收）。</summary>
    public string Status { get; set; } = "已评审";

    /// <summary>获取或设置需求负责人。</summary>
    public string Owner { get; set; } = "架构组";

    /// <summary>获取或设置关联追溯的模型对象稳定标识（如物理表、流程节点或类）。</summary>
    public string? LinkedModelObjectId { get; set; }

    /// <summary>原生需求层级中的父需求；顶层需求为空。</summary>
    public string? ParentId { get; set; }

    /// <summary>源文件风险值，保留模型中定义的具体级别。</summary>
    public string Risk { get; set; } = "";

    /// <summary>
    /// 创建当前需求条目的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public RequirementItem Clone()
    {
        return new RequirementItem
        {
            Id = Id,
            ParentId = ParentId,
            Risk = Risk,
            Code = Code,
            Title = Title,
            Description = Description,
            Priority = Priority,
            Status = Status,
            Owner = Owner,
            LinkedModelObjectId = LinkedModelObjectId
        };
    }
}
