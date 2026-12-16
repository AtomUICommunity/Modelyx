namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示可视化建模图纸的记法与图形语义类别，决定画布的渲染风格与专属工具栏。
/// </summary>
public enum DiagramKind
{
    /// <summary>
    /// 物理数据模型 ER 图（PDM：表、外键与数据库视图）。
    /// </summary>
    PhysicalEr = 0,

    /// <summary>
    /// 逻辑数据模型 ER 图（LDM：逻辑实体、标识符、关系与继承）。
    /// </summary>
    LogicalEr = 1,

    /// <summary>
    /// 概念数据模型图（CDM：概念实体、DataItem、M:N 多对多关系与继承）。
    /// </summary>
    ConceptualEr = 2,

    /// <summary>
    /// 业务流程模型图（BPM：泳道、开始/结束、流程节点、决策网关、资源存储与流转连线）。
    /// </summary>
    BusinessProcess = 3,

    /// <summary>
    /// 面向对象 UML 类图（OOM：类/接口/枚举三段式框图与继承/实现/聚合/组合关系）。
    /// </summary>
    UmlClass = 4,

    /// <summary>
    /// 多模型项目依赖图（PRJ：工作区文档节点与上下游生成依赖关系）。
    /// </summary>
    ProjectDependency = 5,

    /// <summary>
    /// 面向对象 UML 用例图（OOM Use Case：参与者、用例、包含与扩展关系）。
    /// </summary>
    UmlUseCase = 6,

    /// <summary>
    /// 面向对象 UML 时序图（OOM Sequence：生命线与同步/异步消息交互）。
    /// </summary>
    UmlSequence = 7,

    /// <summary>
    /// 面向对象 UML 状态机图（OOM Statechart：初始态、状态、终态与转换）。
    /// </summary>
    UmlStatechart = 8,

    /// <summary>
    /// XML 模式图（XSM：W3C XSD 根元素、复合类型、属性与引用）。
    /// </summary>
    XmlSchema = 9,

    /// <summary>
    /// 企业架构图（EAM：战略/业务/应用/数据/技术五层架构节点与支撑链路）。
    /// </summary>
    EnterpriseArchitecture = 10,

    /// <summary>
    /// 面向对象 UML 活动图（OOM Activity）。
    /// </summary>
    UmlActivity = 11,

    /// <summary>
    /// 面向对象 UML 组件图（OOM Component）。
    /// </summary>
    UmlComponent = 12,

    /// <summary>
    /// 面向对象 UML 部署图（OOM Deployment）。
    /// </summary>
    UmlDeployment = 13,

    /// <summary>
    /// 数据移动与 ETL 血缘模型图（DMM：数据源、清洗转换与目标数仓）。
    /// </summary>
    DataMovement = 14,

    /// <summary>
    /// 自由建模图（FEM：用于架构草图、思维导图与跨领域自由符号组合）。
    /// </summary>
    FreeModel = 15,
    /// <summary>按需求层级和文档顺序显示需求。</summary>
    RequirementsDocument = 16,
    /// <summary>查看需求与设计对象间的追溯关系。</summary>
    RequirementsTraceability = 17
}
