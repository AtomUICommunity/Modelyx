namespace Modeling.Domain.BusinessProcess;

/// <summary>
/// 表示业务流程模型（BPM）中两个流程节点之间的控制流或资源/数据流连线。
/// </summary>
public sealed class BpmFlow
{
    /// <summary>
    /// 初始化业务流程连线实例。
    /// </summary>
    public BpmFlow()
    {
    }

    /// <summary>
    /// 获取或设置流转连线的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置连线在流程图中的显示标签（如“库存充足”、“审批驳回”）。
    /// </summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置起点流程节点的稳定标识。
    /// </summary>
    public string SourceNodeId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置终点流程节点的稳定标识。
    /// </summary>
    public string TargetNodeId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置分支流转条件表达式（常用于决策网关出口）。
    /// </summary>
    public string ConditionExpression { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该连线是否为资源/数据读写流（<c>true</c> 时在画布以虚线渲染）。
    /// </summary>
    public bool IsResourceFlow
    {
        get => Kind == BpmFlowKind.Resource;
        set
        {
            if (value) Kind = BpmFlowKind.Resource;
            else if (Kind == BpmFlowKind.Resource) Kind = BpmFlowKind.Sequence;
        }
    }

    /// <summary>区分顺序流、资源读写、参与方消息流与会话连接。</summary>
    public BpmFlowKind Kind { get; set; }

    /// <summary>源文件流的构造型。</summary>
    public string? Stereotype { get; set; }

    /// <summary>源文件定义的流类型，如 Success。</summary>
    public string? FlowType { get; set; }

    /// <summary>所属包、流程、会话或编排任务。</summary>
    public string? OwnerId { get; set; }

    /// <summary>该消息流所携带的消息格式。</summary>
    public string? MessageFormatId { get; set; }

    /// <summary>边界事件流的宿主流程或活动。</summary>
    public string? EventParentId { get; set; }

    /// <summary>已读取的访问标记，位 1 为读、2 为增、4 为改、8 为删。</summary>
    public int? ResourceAccess { get; set; }

    /// <summary>
    /// 创建当前流程连线的深拷贝副本。
    /// </summary>
    /// <returns>独立流程连线副本。</returns>
    public BpmFlow Clone()
    {
        return new BpmFlow
        {
            Stereotype = Stereotype,
            FlowType = FlowType,
            OwnerId = OwnerId,
            MessageFormatId = MessageFormatId,
            EventParentId = EventParentId,
            ResourceAccess = ResourceAccess,
            Id = Id,
            Label = Label,
            SourceNodeId = SourceNodeId,
            TargetNodeId = TargetNodeId,
            ConditionExpression = ConditionExpression,
            Kind = Kind
        };
    }
}
