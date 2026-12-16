namespace Modeling.Domain.BusinessProcess;

/// <summary>流程模型中连线的业务含义。</summary>
public enum BpmFlowKind
{
    /// <summary>活动间执行的控制流。</summary>
    Sequence,
    /// <summary>流程与资源或变量间的数据读写。</summary>
    Resource,
    /// <summary>参与方、活动或其快捷方式间的消息流。</summary>
    Message,
    /// <summary>参与方和会话节点间的会话连接。</summary>
    Conversation,
    /// <summary>连接文件、扩展对象及业务活动的可追踪依赖。</summary>
    ExtendedDependency
}
