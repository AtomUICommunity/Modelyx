namespace Modeling.Domain.BusinessProcess;

/// <summary>
/// 表示业务流程模型（BPM）中的单个流程节点（开始、结束、任务活动、子流程、决策网关或资源存储）。
/// </summary>
public sealed class BpmNode
{
    /// <summary>
    /// 初始化业务流程节点实例。
    /// </summary>
    public BpmNode()
    {
    }

    /// <summary>
    /// 获取或设置流程节点的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置节点的业务显示名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置节点的规范编码。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置节点的 BPM 图元类型。
    /// </summary>
    public BpmNodeKind Kind { get; set; } = BpmNodeKind.Process;

    /// <summary>
    /// 获取或设置该节点归属的组织泳道稳定标识（未归属泳道时为 <c>null</c>）。
    /// </summary>
    public string? LaneId { get; set; }

    /// <summary>
    /// 获取或设置该节点的业务执行角色或责任岗位说明。
    /// </summary>
    public string Performer { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置节点的详细操作规范与业务描述。
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置可选关联的物理表或逻辑实体稳定标识，用于支撑流程与数据之间的跨模型影响分析。
    /// </summary>
    public string? RelatedDataObjectId { get; set; }

    /// <summary>源文件构造型，例如 Timer 或 Data Object。</summary>
    public string? Stereotype { get; set; }

    /// <summary>源文件嵌入文件的十六进制有效载荷，保留换行和二进制原文。</summary>
    public string? EmbeddedFileContent { get; set; }

    /// <summary>源文件扩展定义的参数块，可能带有长度前缀和多行值，按原文保留。</summary>
    public string? ExtendedAttributesText { get; set; }

    /// <summary>所属包或复合流程的标识。</summary>
    public string? OwnerId { get; set; }

    /// <summary>快捷方式目标的源文件 ObjectID。</summary>
    public string? ShortcutTargetId { get; set; }

    /// <summary>快捷方式目标的源文件类 GUID。</summary>
    public string? ShortcutTargetClassId { get; set; }

    /// <summary>快捷方式中记录的目标包路径。</summary>
    public string? ShortcutPackagePath { get; set; }

    /// <summary>编排任务的发起参与方。</summary>
    public string? InitiatingParticipantId { get; set; }

    /// <summary>编排任务的响应参与方。</summary>
    public string? RespondingParticipantId { get; set; }

    /// <summary>编排任务的发起消息流。</summary>
    public string? InitiatingMessageId { get; set; }

    /// <summary>编排任务的返回消息流。</summary>
    public string? ReturnMessageId { get; set; }

    /// <summary>
    /// 创建当前业务流程节点的深拷贝副本。
    /// </summary>
    /// <returns>独立流程节点副本。</returns>
    public BpmNode Clone()
    {
        return new BpmNode
        {
            Stereotype = Stereotype,
            EmbeddedFileContent = EmbeddedFileContent,
            ExtendedAttributesText = ExtendedAttributesText,
            OwnerId = OwnerId,
            ShortcutTargetId = ShortcutTargetId,
            ShortcutTargetClassId = ShortcutTargetClassId,
            ShortcutPackagePath = ShortcutPackagePath,
            InitiatingParticipantId = InitiatingParticipantId,
            RespondingParticipantId = RespondingParticipantId,
            InitiatingMessageId = InitiatingMessageId,
            ReturnMessageId = ReturnMessageId,
            Id = Id,
            Name = Name,
            Code = Code,
            Kind = Kind,
            LaneId = LaneId,
            Performer = Performer,
            Description = Description,
            RelatedDataObjectId = RelatedDataObjectId
        };
    }
}
