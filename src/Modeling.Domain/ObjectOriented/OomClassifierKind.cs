namespace Modeling.Domain.ObjectOriented;

/// <summary>
/// 表示面向对象模型（OOM / UML 类图）中的分类器种类。
/// </summary>
public enum OomClassifierKind
{
    /// <summary>
    /// 普通具体类（Class）。
    /// </summary>
    Class = 0,

    /// <summary>
    /// 接口（Interface，渲染带 «interface» 构造型）。
    /// </summary>
    Interface = 1,

    /// <summary>
    /// 抽象类（Abstract Class，渲染带 «abstract» 构造型）。
    /// </summary>
    AbstractClass = 2,

    /// <summary>
    /// 枚举类型（Enum，渲染带 «enumeration» 构造型）。
    /// </summary>
    Enum = 3,
    /// <summary>参与系统交互的 UML 角色。</summary>
    Actor = 4,
    /// <summary>参与者对系统提出的 UML 用例。</summary>
    UseCase = 5,

    /// <summary>UML 时序图中的对象生命线实例（UMLObject / Lifeline）。</summary>
    Lifeline = 6,

    /// <summary>UML 活动图动作/活动节点（Activity / Action）。</summary>
    ActivityAction = 7,

    /// <summary>UML 状态机图普通状态节点（State）。</summary>
    State = 8,

    /// <summary>UML 状态机/活动图初始节点（Start / InitialState）。</summary>
    InitialState = 9,

    /// <summary>UML 状态机/活动图终止节点（End / FinalState）。</summary>
    FinalState = 10,

    /// <summary>UML 组件图组件对象（Component）。</summary>
    Component = 11,

    /// <summary>UML 部署图计算节点/服务器（Deployment Node）。</summary>
    DeploymentNode = 12
}
