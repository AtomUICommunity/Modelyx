namespace Modeling.Domain.BusinessProcess;

/// <summary>
/// 表示业务流程模型（BPM / BPMN 流程图）中节点的语义图元类型。
/// </summary>
public enum BpmNodeKind
{
    /// <summary>
    /// 流程开始事件节点（绿色圆形）。
    /// </summary>
    StartEvent = 0,

    /// <summary>
    /// 流程结束事件节点（红色双圈圆形）。
    /// </summary>
    EndEvent = 1,

    /// <summary>
    /// 标准业务处理活动/任务节点（圆角矩形）。
    /// </summary>
    Process = 2,

    /// <summary>
    /// 可分解复合子流程节点（带子流程徽标的双边框圆角矩形）。
    /// </summary>
    SubProcess = 3,

    /// <summary>
    /// 条件决策/分支网关节点（橙色菱形）。
    /// </summary>
    Decision = 4,

    /// <summary>
    /// 并行同步/汇聚网关节点（平行栅栏或加号菱形）。
    /// </summary>
    Synchronization = 5,

    /// <summary>
    /// 数据存储或业务资源节点（青色圆柱体）。
    /// </summary>
    Resource = 6,

    /// <summary>BPMN 数据对象、数据输入输出或关联属性。</summary>
    Variable = 7,

    /// <summary>可附着于活动边界的源文件事件定义。</summary>
    BoundaryEvent = 8,

    /// <summary>消息格式或消息信封。</summary>
    MessageFormat = 9,

    /// <summary>参与方之间的编排任务。</summary>
    ChoreographyTask = 10,

    /// <summary>会话或子会话节点。</summary>
    ConversationNode = 11,

    /// <summary>链接到本地或外部流程的快捷方式。</summary>
    ProcessShortcut = 12,

    /// <summary>流程中可独立定位和引用的文件对象。</summary>
    FileObject = 13,

    /// <summary>由 扩展模型定义构造型与业务字段的对象。</summary>
    ExtendedObject = 14
}
