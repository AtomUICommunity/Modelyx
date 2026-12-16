namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示画布当前激活的 工具箱交互模式（含标准选择、缩放、抓手、属性、删除、图元点放、拖拽连线与自由符号）。
/// </summary>
public enum CanvasToolMode
{
    /// <summary>标准指针选择、框选、拖拽与缩放模式。</summary>
    Pointer = 0,

    /// <summary>抓手平移画布模式（Grabber）。</summary>
    Grabber = 1,

    /// <summary>点击放大画布模式（Zoom In）。</summary>
    ZoomIn = 2,

    /// <summary>点击缩小画布模式（Zoom Out）。</summary>
    ZoomOut = 3,

    /// <summary>框选区域缩放模式（Zoom Box）。</summary>
    ZoomBox = 4,

    /// <summary>属性探针模式（点击图元自动展开属性检查器）。</summary>
    Properties = 5,

    /// <summary>剪刀删除模式（点击任意图元、批注或连线即删除）。</summary>
    Delete = 6,

    /// <summary>放置 PDM 物理表（Table）。</summary>
    PlaceTable = 10,

    /// <summary>放置预定义标准审计表模板（Predefined Audit Table）。</summary>
    PlaceAuditTable = 11,

    /// <summary>放置 PDM 数据库视图（View）。</summary>
    PlaceView = 12,

    /// <summary>放置 PDM 存储过程标注节点（Procedure）。</summary>
    PlaceProcedure = 13,

    /// <summary>放置模型包容器框（Package）。</summary>
    PlacePackage = 14,

    /// <summary>放置架构分组区域框（Area）。</summary>
    PlaceArea = 15,

    /// <summary>放置黄色便签批注（Note）。</summary>
    PlaceNote = 16,

    /// <summary>放置图纸标题块（Title Block）。</summary>
    PlaceTitle = 17,

    /// <summary>放置自由标注文本（Text）。</summary>
    PlaceText = 18,

    /// <summary>放置外部文件附件对象（File Object）。</summary>
    PlaceFileObject = 19,

    /// <summary>放置自由矢量矩形（Rectangle）。</summary>
    PlaceRect = 20,

    /// <summary>放置自由矢量圆角矩形（Rounded Rectangle）。</summary>
    PlaceRoundedRect = 21,

    /// <summary>放置自由矢量椭圆（Ellipse）。</summary>
    PlaceEllipse = 22,

    /// <summary>放置自由矢量直线（Line）。</summary>
    PlaceLine = 23,

    /// <summary>放置自由矢量弧线（Arc）。</summary>
    PlaceArc = 24,

    /// <summary>放置自由矢量多段折线（Polyline）。</summary>
    PlacePolyline = 25,

    /// <summary>拖拽连线：PDM 外键引用（Reference）。</summary>
    ConnectReference = 30,

    /// <summary>拖拽连线：批注虚线（NoteLink）。</summary>
    ConnectNoteLink = 31,

    /// <summary>放置 CDM 概念实体（Entity）。</summary>
    PlaceCdmEntity = 40,

    /// <summary>放置 CDM 泛化继承枢纽（Inheritance）。</summary>
    PlaceCdmInheritance = 41,

    /// <summary>拖拽连线：CDM 1:N 概念关系。</summary>
    ConnectCdmRel = 42,

    /// <summary>拖拽连线：CDM M:N 多对多概念关系。</summary>
    ConnectCdmM2N = 43,

    /// <summary>拖拽连线：CDM 实体继承（从子实体拖至父实体或已有 ISA 枢纽）。</summary>
    ConnectCdmInheritance = 44,

    /// <summary>放置 LDM 逻辑实体（Logical Entity）。</summary>
    PlaceLdmEntity = 50,

    /// <summary>拖拽连线：LDM 逻辑关系。</summary>
    ConnectLdmRel = 51,

    /// <summary>拖拽连线：LDM 逻辑实体继承（从子实体拖至父实体或已有 ISA 枢纽）。</summary>
    ConnectLdmInheritance = 52,

    /// <summary>新增 BPM 组织泳道（Swimlane）。</summary>
    PlaceBpmLane = 60,

    /// <summary>放置 BPM 开始事件（Start）。</summary>
    PlaceBpmStart = 61,

    /// <summary>放置 BPM 标准流程活动（Process）。</summary>
    PlaceBpmProcess = 62,

    /// <summary>放置 BPM 复合子流程（Sub-Process）。</summary>
    PlaceBpmSubProcess = 63,

    /// <summary>放置 BPM 决策网关（Decision）。</summary>
    PlaceBpmDecision = 64,

    /// <summary>放置 BPM 并行同步网关（Synchronization）。</summary>
    PlaceBpmSync = 65,

    /// <summary>放置 BPM 资源数据存储（Resource）。</summary>
    PlaceBpmResource = 66,

    /// <summary>放置 BPM 结束事件（End）。</summary>
    PlaceBpmEnd = 67,

    /// <summary>拖拽连线：BPM 流程控制流（Flow）。</summary>
    ConnectBpmFlow = 68,

    /// <summary>拖拽连线：BPM 数据资源流（Resource Flow）。</summary>
    ConnectBpmResourceFlow = 69,

    /// <summary>放置 OOM UML 类（Class）。</summary>
    PlaceOomClass = 80,

    /// <summary>放置 OOM UML 接口（Interface）。</summary>
    PlaceOomInterface = 81,

    /// <summary>放置 OOM UML 抽象类（Abstract Class）。</summary>
    PlaceOomAbstract = 82,

    /// <summary>放置 OOM UML 枚举（Enum）。</summary>
    PlaceOomEnum = 83,

    /// <summary>拖拽连线：UML 继承（Generalization）。</summary>
    ConnectOomInheritance = 84,

    /// <summary>拖拽连线：UML 实现（Realization）。</summary>
    ConnectOomRealization = 85,

    /// <summary>拖拽连线：UML 组合（Composition）。</summary>
    ConnectOomComposition = 86,

    /// <summary>拖拽连线：UML 聚合（Aggregation）。</summary>
    ConnectOomAggregation = 87,

    /// <summary>拖拽连线：UML 关联（Association）。</summary>
    ConnectOomAssociation = 88,

    /// <summary>拖拽连线：UML 依赖（Dependency）。</summary>
    ConnectOomDependency = 89,

    /// <summary>放置 UML 用例图参与者（Actor）。</summary>
    PlaceUmlActor = 90,

    /// <summary>放置 UML 用例（Use Case）。</summary>
    PlaceUmlUseCase = 91,

    /// <summary>放置 UML 时序图生命线（Lifeline）。</summary>
    PlaceUmlLifeline = 92,

    /// <summary>放置 UML 状态图普通状态（State）。</summary>
    PlaceUmlState = 93,

    /// <summary>放置 UML 状态图初始伪状态（Initial）。</summary>
    PlaceUmlInitial = 94,

    /// <summary>放置 UML 状态图终态（Final）。</summary>
    PlaceUmlFinal = 95,

    /// <summary>放置 XSM XML Schema 元素（Element）。</summary>
    PlaceXsmElement = 100,

    /// <summary>放置 XSM XML Schema 复合类型（ComplexType）。</summary>
    PlaceXsmComplexType = 101,

    /// <summary>放置 EAM 企业架构分层节点（Architecture Node）。</summary>
    PlaceEamNode = 110,

    /// <summary>放置 UML 活动图动作节点（Action）。</summary>
    PlaceUmlActivity = 111,

    /// <summary>放置 UML 组件图组件框（Component）。</summary>
    PlaceUmlComponent = 112,

    /// <summary>放置 UML 部署图三维节点（Node）。</summary>
    PlaceUmlNode = 113,

    /// <summary>放置 DMM 数据源节点（Source）。</summary>
    PlaceDmmSource = 114,

    /// <summary>放置 DMM 转换清洗节点（Transform）。</summary>
    PlaceDmmTransform = 115,

    /// <summary>放置 DMM 目标数仓节点（Target）。</summary>
    PlaceDmmTarget = 116,

    /// <summary>拖拽连线：通用模型关联（用例/时序/状态/活动/组件/部署/XSM/EAM/DMM/PRJ）。</summary>
    ConnectGeneric = 120,
    /// <summary>创建 UML 用例包含依赖。</summary>
    ConnectUmlInclude = 121,
    /// <summary>创建 UML 用例扩展依赖。</summary>
    ConnectUmlExtend = 122,
    /// <summary>放置 BPMN 数据对象。</summary>
    PlaceBpmVariable = 123,
    /// <summary>放置可复用的消息格式。</summary>
    PlaceBpmMessageFormat = 124,
    /// <summary>放置会话节点。</summary>
    PlaceBpmConversation = 125,
    /// <summary>放置编排活动。</summary>
    PlaceBpmChoreography = 126,
    /// <summary>放置可作为消息流端点的参与者。</summary>
    PlaceBpmParticipant = 127,
    /// <summary>在已有活动边界上附着事件。</summary>
    PlaceBpmBoundaryEvent = 128,
    /// <summary>放置当前所选活动的流程快捷方式。</summary>
    PlaceBpmShortcut = 129,
    /// <summary>在参与者或活动间传递消息。</summary>
    ConnectBpmMessageFlow = 130,
    /// <summary>将会话与参与者关联。</summary>
    ConnectBpmConversation = 131,
    /// <summary>放置可嵌入内容的文件对象。</summary>
    PlaceBpmFileObject = 160,
    /// <summary>放置可编辑构造型的扩展对象。</summary>
    PlaceBpmExtendedObject = 161,
    /// <summary>创建源文件扩展依赖。</summary>
    ConnectBpmExtendedDependency = 162
}
