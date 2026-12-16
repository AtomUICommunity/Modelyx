namespace Modeling.Domain.ObjectOriented;

/// <summary>
/// 表示面向对象模型（OOM / UML 类图）中分类器之间的关系种类。
/// </summary>
public enum OomRelationKind
{
    /// <summary>
    /// 关联关系（Association，实线箭头）。
    /// </summary>
    Association = 0,

    /// <summary>
    /// 继承/泛化关系（Inheritance，实线空心三角箭头）。
    /// </summary>
    Inheritance = 1,

    /// <summary>
    /// 接口实现关系（Realization，虚线空心三角箭头）。
    /// </summary>
    Realization = 2,

    /// <summary>
    /// 聚合关系（Aggregation，空心菱形）。
    /// </summary>
    Aggregation = 3,

    /// <summary>
    /// 组合关系（Composition，实心菱形）。
    /// </summary>
    Composition = 4,

    /// <summary>
    /// 依赖关系（Dependency，虚线开放箭头）。
    /// </summary>
    Dependency = 5,
    /// <summary>从基本用例指向被包含用例。</summary>
    Include = 6,
    /// <summary>从扩展用例指向被扩展的基本用例。</summary>
    Extend = 7,
    /// <summary>参与者和用例间的通信关联。</summary>
    UseCaseAssociation = 8,

    /// <summary>UML 时序图生命线之间的交互消息（Message）。</summary>
    Message = 9,

    /// <summary>UML 状态机图状态转换连线（Transition）。</summary>
    Transition = 10,

    /// <summary>UML 活动图控制流/对象流连线（ActivityFlow）。</summary>
    ActivityFlow = 11,

    /// <summary>UML 部署图节点通信关联（NodeAssociation）。</summary>
    NodeLink = 12
}
