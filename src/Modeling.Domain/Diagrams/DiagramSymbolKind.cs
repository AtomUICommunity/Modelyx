namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示通用多模型图纸节点的图形形状与语义类别。
/// </summary>
public enum DiagramSymbolKind
{
    /// <summary>
    /// PDM 数据库视图卡片。
    /// </summary>
    DatabaseView = 0,

    /// <summary>
    /// CDM 概念实体卡片。
    /// </summary>
    ConceptualEntity = 1,

    /// <summary>
    /// CDM/LDM 继承半圆/三角枢纽节点。
    /// </summary>
    InheritanceHub = 2,

    /// <summary>
    /// LDM 逻辑实体卡片。
    /// </summary>
    LogicalEntity = 3,

    /// <summary>
    /// BPM 流程开始事件节点（绿色圆）。
    /// </summary>
    BpmStart = 4,

    /// <summary>
    /// BPM 流程结束事件节点（红色双圆）。
    /// </summary>
    BpmEnd = 5,

    /// <summary>
    /// BPM 标准流程活动节点（圆角矩形）。
    /// </summary>
    BpmProcess = 6,

    /// <summary>
    /// BPM 复合子流程节点（双边框圆角矩形）。
    /// </summary>
    BpmSubProcess = 7,

    /// <summary>
    /// BPM 决策/分支网关节点（菱形）。
    /// </summary>
    BpmDecision = 8,

    /// <summary>
    /// BPM 并行同步网关节点（加号菱形）。
    /// </summary>
    BpmSynchronization = 9,

    /// <summary>
    /// BPM 业务资源/数据存储节点（圆柱体）。
    /// </summary>
    BpmResource = 10,

    /// <summary>
    /// OOM UML 分类器三段式类框（类/接口/抽象类/枚举）。
    /// </summary>
    UmlClassifier = 11,

    /// <summary>
    /// PRJ 多模型项目文档节点。
    /// </summary>
    ProjectDocument = 12,

    /// <summary>
    /// UML 用例图参与者火柴人（Actor）。
    /// </summary>
    UmlActor = 13,

    /// <summary>
    /// UML 用例图椭圆用例（Use Case）。
    /// </summary>
    UmlUseCase = 14,

    /// <summary>
    /// UML 时序图对象生命线（Lifeline）。
    /// </summary>
    UmlLifeline = 15,

    /// <summary>
    /// UML 状态图普通状态圆角矩形（State）。
    /// </summary>
    UmlState = 16,

    /// <summary>
    /// UML 状态图初始伪状态黑圆（Initial State）。
    /// </summary>
    UmlInitialState = 17,

    /// <summary>
    /// UML 状态图终态牛眼圆（Final State）。
    /// </summary>
    UmlFinalState = 18,

    /// <summary>
    /// XSM XML Schema 元素节点（Element）。
    /// </summary>
    XsmElement = 19,

    /// <summary>
    /// XSM XML Schema 复合类型节点（ComplexType）。
    /// </summary>
    XsmComplexType = 20,

    /// <summary>
    /// EAM 企业架构分层节点（战略/业务/应用/数据/技术）。
    /// </summary>
    EamNode = 21,

    /// <summary>
    /// UML 活动图动作节点（Action）。
    /// </summary>
    UmlActivityAction = 22,

    /// <summary>
    /// UML 组件图组件框（双端口组件图标）。
    /// </summary>
    UmlComponent = 23,

    /// <summary>
    /// UML 部署图三维服务器/节点立方体（Deployment Node）。
    /// </summary>
    UmlNode = 24,

    /// <summary>
    /// DMM 数据移动数据源节点（Source）。
    /// </summary>
    DmmSource = 25,

    /// <summary>
    /// DMM 数据移动 ETL 转换算子节点（Transform）。
    /// </summary>
    DmmTransform = 26,

    /// <summary>
    /// DMM 数据移动目标数仓节点（Target）。
    /// </summary>
    DmmTarget = 27,

    /// <summary>变量或数据对象。</summary>
    BpmVariable = 40,

    /// <summary>边界事件。</summary>
    BpmBoundaryEvent = 41,

    /// <summary>消息格式。</summary>
    BpmMessageFormat = 42,

    /// <summary>编排任务。</summary>
    BpmChoreographyTask = 43,

    /// <summary>会话。</summary>
    BpmConversationNode = 44,

    /// <summary>流程快捷方式。</summary>
    BpmProcessShortcut = 45,

    /// <summary>组织泳道、池或参与方。</summary>
    BpmParticipant = 46,

    /// <summary>仅组织泳道图形的布局分组。</summary>
    BpmLaneGroup = 47,
    /// <summary>嵌入或引用文件的图符，文件名显示在文档图标下方。</summary>
    BpmFileObject = 70,
    /// <summary>扩展模型对象的构造型与名称图符。</summary>
    BpmExtendedObject = 71,
    /// <summary>XML 模型组。</summary>
    XsmGroup = 48,
    /// <summary>XML 序列、选择和任意顺序的组合器。</summary>
    XsmGroupParticle = 49,
    /// <summary>XML 通配符。</summary>
    XsmAny = 50,
    /// <summary>XML 简单类型。</summary>
    XsmSimpleType = 51,
    /// <summary>XML 属性。</summary>
    XsmAttribute = 52,
    /// <summary>XML 属性组。</summary>
    XsmAttributeGroup = 53,
    /// <summary>DMM 的数据库、服务、复制过程或控制步骤，类型由原生图符与对象共同标识。</summary>
    DmmObject = 54
}
