using Modeling.Domain.Diagrams;
using Modeling.Workbench.Canvas;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Services;

/// <summary>
/// 构造符合源文件 布局的右侧工具箱（Toolbox）分组清单，
/// 包括 Standard 通用操作组、随当前图纸类型自动切换的专属建模工具组、Free Symbols 自由图形组及 Predefined Symbols 预定义模板组。
/// </summary>
public static class ToolboxCatalogBuilder
{
    // 24x24 标准矢量图标路径（仿 经典工具图标语义）
    private const string IconPointer = "M5,3 L5,19 L9.5,14.8 L12.5,21 L14.8,19.9 L11.8,13.8 L18,13.8 Z";
    private const string IconGrabber = "M9,11 V6 A1,1 0 0 1 11,6 V10 H12 V4.5 A1,1 0 0 1 14,4.5 V10 H15 V6 A1,1 0 0 1 17,6 V11 H18 V8.5 A1,1 0 0 1 20,8.5 V15 C20,18.5 17.5,21 14,21 H11 C8.5,21 7,19.5 6,17.5 L3.8,13.5 A1.2,1.2 0 0 1 5.8,12.2 L8,14 V11 Z";
    private const string IconZoomIn = "M10,3 A7,7 0 1 0 10,17 A7,7 0 1 0 10,3 Z M15.5,15.5 L21,21 M7,10 H13 M10,7 V13";
    private const string IconZoomOut = "M10,3 A7,7 0 1 0 10,17 A7,7 0 1 0 10,3 Z M15.5,15.5 L21,21 M7,10 H13";
    private const string IconZoomBox = "M3,3 H8 V5 H5 V8 H3 Z M16,3 H21 V8 H19 V5 H16 Z M3,16 H5 V19 H8 V21 H3 Z M19,16 H21 V21 H16 V19 H19 Z M11,8 A3,3 0 1 0 11,14 A3,3 0 1 0 11,8 Z M13.5,13.5 L16,16";
    private const string IconProperties = "M4,4 H20 V20 H4 Z M7,8 H17 M7,12 H17 M7,16 H13";
    private const string IconScissors = "M6,5 A2.5,2.5 0 1 0 6,10 A2.5,2.5 0 1 0 6,5 Z M6,14 A2.5,2.5 0 1 0 6,19 A2.5,2.5 0 1 0 6,14 Z M8.5,8.5 L20,17 M8.5,15.5 L20,7";

    private const string IconTable = "M3,4 H21 V20 H3 Z M3,9 H21 M9,9 V20 M15,9 V20 M3,14 H21";
    private const string IconView = "M3,5 H21 V19 H3 Z M3,10 H21 M7,14 H17 M7,17 H14";
    private const string IconReference = "M3,4 H10 V9 H3 Z M14,15 H21 V20 H14 Z M10,6.5 H17.5 V15 M15,12.5 L17.5,15 L20,12.5";
    private const string IconProcedure = "M12,3 L14,6 L17.5,5.5 L17.5,9 L20.5,11 L18.5,14 L19.5,17.5 L16,18 L14,21 L11,19 L7.5,20 L6.5,16.5 L3.5,15 L5,12 L3.5,9 L6.5,7.5 L7.5,4 L11,5 Z M12,9 A3,3 0 1 0 12,15 A3,3 0 1 0 12,9 Z";
    private const string IconPackage = "M3,6 H10 L12,8 H21 V19 H3 Z";
    private const string IconArea = "M3,4 H21 V20 H3 Z M6,7 H13 V10 H6 Z";
    private const string IconFileObject = "M5,3 H14 L19,8 V21 H5 Z M14,3 V8 H19 M8,12 H16 M8,16 H14";
    private const string IconNote = "M4,3 H20 V15 L15,20 H4 Z M15,20 V15 H20 M7,8 H17 M7,12 H15";
    private const string IconNoteLink = "M4,18 L9,13 M11,11 L15,7 M17,5 L20,2 M3,15 H7 V19 H3 Z M17,3 H21 V7 H17 Z";
    private const string IconTitle = "M3,5 H21 V19 H3 Z M3,10 H21 M11,10 V19 M6,7.5 H16";
    private const string IconText = "M4,5 H20 V8 H18 V7 H13.5 V17 H15.5 V19 H8.5 V17 H10.5 V7 H6 V8 H4 Z";
    private const string IconLine = "M4,19 L20,5";
    private const string IconArc = "M4,18 C6,7 14,5 20,7";
    private const string IconRect = "M3,6 H21 V18 H3 Z";
    private const string IconRoundedRect = "M6,6 H18 A3,3 0 0 1 21,9 V15 A3,3 0 0 1 18,18 H6 A3,3 0 0 1 3,15 V9 A3,3 0 0 1 6,6 Z";
    private const string IconEllipse = "M12,5 A9,7 0 1 0 12,19 A9,7 0 1 0 12,5 Z";
    private const string IconPolyline = "M3,17 L8,9 L14,15 L21,6";

    private const string IconEntity = "M4,5 H20 A2,2 0 0 1 22,7 V17 A2,2 0 0 1 20,19 H4 A2,2 0 0 1 2,17 V7 A2,2 0 0 1 4,5 Z M2,10 H22";
    private const string IconInheritance = "M12,4 L20,16 H4 Z M12,16 V21";
    private const string IconManyToMany = "M3,12 H21 M3,8 L7,12 L3,16 M21,8 L17,12 L21,16";
    private const string IconLane = "M3,4 H21 V20 H3 Z M7,4 V20 M7,12 H21";
    private const string IconStart = "M12,5 A7,7 0 1 0 12,19 A7,7 0 1 0 12,5 Z";
    private const string IconEnd = "M12,4 A8,8 0 1 0 12,20 A8,8 0 1 0 12,4 Z M12,7.5 A4.5,4.5 0 1 0 12,16.5 A4.5,4.5 0 1 0 12,7.5 Z";
    private const string IconDecision = "M12,3 L21,12 L12,21 L3,12 Z";
    private const string IconSync = "M12,3 L21,12 L12,21 L3,12 Z M12,8 V16 M8,12 H16";
    private const string IconResource = "M5,7 A7,2.5 0 1 0 19,7 A7,2.5 0 1 0 5,7 Z M5,7 V17 A7,2.5 0 0 0 19,17 V7";
    private const string IconFlow = "M3,12 H19 M14,7 L19,12 L14,17";
    private const string IconClass = "M4,3 H20 V21 H4 Z M4,8 H20 M4,14 H20";
    private const string IconActor = "M12,3 A2.5,2.5 0 1 0 12,8 A2.5,2.5 0 1 0 12,3 Z M12,8 V15 M7,11 H17 M12,15 L8,21 M12,15 L16,21";
    private const string IconLifeline = "M5,3 H19 V9 H5 Z M12,9 V21";
    private const string IconXml = "M8,7 L3,12 L8,17 M16,7 L21,12 L16,17 M13.5,5 L10.5,19";
    private const string IconLayer = "M12,3 L21,8 L12,13 L3,8 Z M3,13 L12,18 L21,13 M3,17 L12,22 L21,17";

    /// <summary>
    /// 根据当前活动图纸的模型记法类别，生成完整的右侧工具箱分组列表，并同步高亮当前激活工具。
    /// </summary>
    /// <param name="diagramKind">当前活动图纸类别。</param>
    /// <param name="activeTool">当前选中的画布工具模式。</param>
    /// <returns>完整工具箱分组集合。</returns>
    public static IReadOnlyList<ToolboxGroupViewModel> BuildForDiagram(DiagramKind diagramKind, CanvasToolMode activeTool)
    {
        List<ToolboxGroupViewModel> groups = [];

        // 1. Standard 分组
        groups.Add(new ToolboxGroupViewModel(
            "Standard",
            isExpanded: true,
            [
                Item(CanvasToolMode.ZoomBox, "框选缩放", "拖拽框选区域快速放大画布", IconZoomBox, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceArea, "架构分区", "在画布上放置分组分区框 (Area)", IconArea, "#52C41A", activeTool)
            ]));

        // 2. 当前图纸专属建模工具组（首行固定 6 个经典工具：指针、抓手、放大、缩小、属性、剪刀删除）
        string diagramGroupTitle = diagramKind switch
        {
            DiagramKind.ConceptualEr => "Conceptual Diagram",
            DiagramKind.LogicalEr => "Logical Diagram",
            DiagramKind.BusinessProcess => "Business Process Diagram",
            DiagramKind.UmlClass => "Class Diagram",
            DiagramKind.UmlUseCase => "Use Case Diagram",
            DiagramKind.UmlSequence => "Sequence Diagram",
            DiagramKind.UmlStatechart => "Statechart Diagram",
            DiagramKind.XmlSchema => "XML Schema Diagram",
            DiagramKind.EnterpriseArchitecture => "Enterprise Architecture",
            DiagramKind.UmlActivity => "Activity Diagram",
            DiagramKind.UmlComponent => "Component Diagram",
            DiagramKind.UmlDeployment => "Deployment Diagram",
            DiagramKind.DataMovement => "Data Movement (ETL)",
            DiagramKind.FreeModel => "Free Model Diagram",
            DiagramKind.ProjectDependency => "Project Diagram",
            _ => "Physical Diagram"
        };

        List<ToolboxItemViewModel> diagramItems =
        [
            Item(CanvasToolMode.Pointer, "指针选择", "选择、框选、拖拽与缩放图元 (Esc 返回)", IconPointer, "#262626", activeTool),
            Item(CanvasToolMode.Grabber, "抓手平移", "拖拽平移画布视口 (或按住空格/中键)", IconGrabber, "#262626", activeTool),
            Item(CanvasToolMode.ZoomIn, "放大", "点击画布逐步放大视图", IconZoomIn, "#1677FF", activeTool),
            Item(CanvasToolMode.ZoomOut, "缩小", "点击画布逐步缩小视图", IconZoomOut, "#1677FF", activeTool),
            Item(CanvasToolMode.Properties, "属性探针", "点击图元立即打开并聚焦右侧属性面板", IconProperties, "#722ED1", activeTool),
            Item(CanvasToolMode.Delete, "剪刀删除", "点击任意图元、批注或连线直接移除", IconScissors, "#FF4D4F", activeTool)
        ];

        // 追加工种专属图元与拖拽连线工具
        diagramItems.AddRange(BuildDiagramSpecificItems(diagramKind, activeTool));

        // 追加工种内常用批注与自由矢量（还原源文件 Physical Diagram 下半区布局）
        diagramItems.AddRange(
        [
            Item(CanvasToolMode.PlaceFileObject, "文件对象", "放置外部规范或文档附件符号 (File Object)", IconFileObject, "#722ED1", activeTool),
            Item(CanvasToolMode.PlaceNote, "注释便签", "点击画布放置黄色便签注释 (Note)", IconNote, "#FAAD14", activeTool),
            Item(CanvasToolMode.ConnectNoteLink, "批注连线", "拖拽连接便签与表、节点或关系连线 (Note Link)", IconNoteLink, "#FA8C16", activeTool),
            Item(CanvasToolMode.PlaceTitle, "标题块", "放置图纸元数据标题块 (Title)", IconTitle, "#2F54EB", activeTool),
            Item(CanvasToolMode.PlaceText, "自由文本", "放置自由文字说明 (Text)", IconText, "#595959", activeTool),
            Item(CanvasToolMode.PlaceLine, "直线", "放置自由矢量直线 (Line)", IconLine, "#262626", activeTool),
            Item(CanvasToolMode.PlaceArc, "弧线", "放置自由矢量弧线 (Arc)", IconArc, "#1677FF", activeTool),
            Item(CanvasToolMode.PlaceRect, "矩形", "放置自由矢量矩形 (Rectangle)", IconRect, "#1677FF", activeTool),
            Item(CanvasToolMode.PlaceEllipse, "椭圆", "放置自由矢量椭圆 (Ellipse)", IconEllipse, "#EB2F96", activeTool),
            Item(CanvasToolMode.PlaceRoundedRect, "圆角矩形", "放置自由矢量圆角矩形 (Rounded Rectangle)", IconRoundedRect, "#13C2C2", activeTool),
            Item(CanvasToolMode.PlacePolyline, "多段折线", "放置自由矢量折线 (Polyline)", IconPolyline, "#722ED1", activeTool)
        ]);

        groups.Add(new ToolboxGroupViewModel(diagramGroupTitle, isExpanded: true, diagramItems));

        // 3. Predefined Symbols 分组
        groups.Add(new ToolboxGroupViewModel(
            "Predefined Symbols",
            isExpanded: false,
            [
                Item(CanvasToolMode.PlaceAuditTable, "标准审计表", "一键放置带 Id/BizCode/CreatedAt/UpdatedAt/IsDeleted 的企业审计表", IconTable, "#13C2C2", activeTool),
                Item(CanvasToolMode.PlacePackage, "子系统包框", "放置标准包/主题域容器框 (Package)", IconPackage, "#D48806", activeTool),
                Item(CanvasToolMode.PlaceTitle, "标准图签框", "放置图纸标准版本与日期图签框", IconTitle, "#2F54EB", activeTool)
            ]));

        return groups;
    }

    /// <summary>
    /// 根据图纸类别返回专属的图元放置工具与拖拽连线工具。
    /// </summary>
    /// <param name="diagramKind">图纸类别。</param>
    /// <param name="activeTool">当前激活工具。</param>
    /// <returns>专属建模工具集合。</returns>
    private static IEnumerable<ToolboxItemViewModel> BuildDiagramSpecificItems(DiagramKind diagramKind, CanvasToolMode activeTool)
    {
        return diagramKind switch
        {
            DiagramKind.ConceptualEr =>
            [
                Item(CanvasToolMode.PlacePackage, "包 (Package)", "在画布放置概念主题包框", IconPackage, "#D48806", activeTool),
                Item(CanvasToolMode.PlaceCdmEntity, "概念实体", "点击画布放置 CDM 概念实体", IconEntity, "#08979C", activeTool),
                Item(CanvasToolMode.ConnectCdmRel, "1:N 关系", "从实体拖拽至另一实体建立 1:N 概念关系", IconReference, "#08979C", activeTool),
                Item(CanvasToolMode.ConnectCdmM2N, "M:N 多对多", "拖拽建立多对多概念关系（转 LDM 自动拆表）", IconManyToMany, "#FA8C16", activeTool),
                Item(CanvasToolMode.ConnectCdmInheritance, "继承 (Inheritance)", "从子实体拖拽至父实体建立继承；拖至已有 ISA 枢纽可追加多子类", IconInheritance, "#FA8C16", activeTool)
            ],
            DiagramKind.LogicalEr =>
            [
                Item(CanvasToolMode.PlacePackage, "包 (Package)", "在画布放置逻辑主题包框", IconPackage, "#D48806", activeTool),
                Item(CanvasToolMode.PlaceLdmEntity, "逻辑实体", "点击画布放置 LDM 逻辑实体", IconEntity, "#722ED1", activeTool),
                Item(CanvasToolMode.ConnectLdmRel, "逻辑关系", "从子实体拖拽至父实体建立逻辑外键关系", IconReference, "#722ED1", activeTool),
                Item(CanvasToolMode.ConnectLdmInheritance, "继承 (Inheritance)", "从子逻辑实体拖拽至父实体建立继承；拖至已有 ISA 枢纽可追加多子类", IconInheritance, "#FA8C16", activeTool)
            ],
            DiagramKind.BusinessProcess =>
            [
                Item(CanvasToolMode.PlaceBpmLane, "组织泳道", "点击画布新增横向组织泳道 (Swimlane)", IconLane, "#722ED1", activeTool),
                Item(CanvasToolMode.PlaceBpmStart, "开始事件", "放置 BPM 流程开始事件节点", IconStart, "#52C41A", activeTool),
                Item(CanvasToolMode.PlaceBpmProcess, "流程活动", "放置 BPM 标准业务流程节点", IconRoundedRect, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceBpmSubProcess, "复合子流程", "放置双边框 BPM 复合子流程节点", IconRect, "#2F54EB", activeTool),
                Item(CanvasToolMode.PlaceBpmDecision, "决策网关", "放置菱形条件分支决策网关", IconDecision, "#FA8C16", activeTool),
                Item(CanvasToolMode.PlaceBpmSync, "并行网关", "放置加号菱形并行同步网关", IconSync, "#722ED1", activeTool),
                Item(CanvasToolMode.PlaceBpmResource, "数据资源", "放置圆柱形业务数据资源存储", IconResource, "#13C2C2", activeTool),
                Item(CanvasToolMode.PlaceBpmEnd, "结束事件", "放置双圆红框流程结束节点", IconEnd, "#FF4D4F", activeTool),
                Item(CanvasToolMode.ConnectBpmFlow, "控制流", "从一个流程节点拖拽至下一个节点创建控制流", IconFlow, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectBpmResourceFlow, "资源流", "拖拽创建虚线数据读写资源流", IconNoteLink, "#13C2C2", activeTool),
                Item(CanvasToolMode.PlaceBpmVariable, "数据对象", "点击图纸放置数据对象", IconEntity, "#13C2C2", activeTool),
                Item(CanvasToolMode.PlaceBpmFileObject, "文件对象", "放置文件对象，在属性中编辑内嵌文本", IconNote, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceBpmExtendedObject, "扩展对象", "放置带构造型的扩展对象", IconRect, "#722ED1", activeTool),
                Item(CanvasToolMode.ConnectBpmExtendedDependency, "扩展依赖", "从文件、扩展对象或活动拖至其依赖对象", IconNoteLink, "#722ED1", activeTool),
                Item(CanvasToolMode.PlaceBpmMessageFormat, "消息格式", "点击图纸放置消息格式", IconNote, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceBpmParticipant, "参与者", "点击图纸放置参与者", IconLane, "#722ED1", activeTool),
                Item(CanvasToolMode.PlaceBpmConversation, "会话", "点击图纸放置会话节点", IconDecision, "#722ED1", activeTool),
                Item(CanvasToolMode.PlaceBpmChoreography, "编排活动", "放置编排活动，在属性中指定发起和响应参与者", IconRoundedRect, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceBpmBoundaryEvent, "边界事件", "点击已有活动，事件将附着在最近的边界", IconStart, "#FA8C16", activeTool),
                Item(CanvasToolMode.PlaceBpmShortcut, "流程快捷方式", "先用指针选择目标活动，再点击图纸放置其快捷方式", IconReference, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectBpmMessageFlow, "消息流", "从发送参与者或活动拖到接收参与者或活动", IconFlow, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectBpmConversation, "会话连接", "在参与者与会话节点之间拖拽连线", IconNoteLink, "#722ED1", activeTool)
            ],
            DiagramKind.UmlClass =>
            [
                Item(CanvasToolMode.PlacePackage, "命名空间包", "放置 UML Package 包框", IconPackage, "#D48806", activeTool),
                Item(CanvasToolMode.PlaceOomClass, "类 (Class)", "点击画布放置 UML 三段式类框", IconClass, "#2F54EB", activeTool),
                Item(CanvasToolMode.PlaceOomInterface, "接口", "放置 <<interface>> UML 接口框", IconClass, "#13C2C2", activeTool),
                Item(CanvasToolMode.PlaceOomAbstract, "抽象类", "放置 <<abstract>> 抽象基类框", IconClass, "#722ED1", activeTool),
                Item(CanvasToolMode.PlaceOomEnum, "枚举", "放置 <<enumeration>> 枚举框", IconClass, "#FA8C16", activeTool),
                Item(CanvasToolMode.ConnectOomInheritance, "继承", "从子类拖拽至父类建立 UML 继承关系", IconInheritance, "#2F54EB", activeTool),
                Item(CanvasToolMode.ConnectOomRealization, "实现", "从实现类拖拽至接口建立 UML 实现关系", IconNoteLink, "#13C2C2", activeTool),
                Item(CanvasToolMode.ConnectOomComposition, "组合", "拖拽建立实心菱形组合关系", IconDecision, "#262626", activeTool),
                Item(CanvasToolMode.ConnectOomAggregation, "聚合", "拖拽建立空心菱形聚合关系", IconDecision, "#595959", activeTool),
                Item(CanvasToolMode.ConnectOomAssociation, "关联", "拖拽建立类间关联关系", IconFlow, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectOomDependency, "依赖", "拖拽建立虚线依赖关系", IconNoteLink, "#8C8C8C", activeTool)
            ],
            DiagramKind.UmlUseCase =>
            [
                Item(CanvasToolMode.PlaceUmlActor, "参与者", "点击画布放置 UML 用例图火柴人参与者 (Actor)", IconActor, "#2F54EB", activeTool),
                Item(CanvasToolMode.PlaceUmlUseCase, "用例", "点击画布放置椭圆业务用例 (Use Case)", IconEllipse, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectOomAssociation, "关联", "拖拽连接参与者与用例", IconFlow, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectUmlInclude, "包含 «include»", "从基本用例拖到被包含的用例", IconFlow, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectUmlExtend, "扩展 «extend»", "从扩展用例拖到被扩展的用例", IconFlow, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectOomDependency, "依赖", "从依赖方用例拖到供应方用例", IconFlow, "#1677FF", activeTool)
            ],
            DiagramKind.UmlSequence =>
            [
                Item(CanvasToolMode.PlaceUmlLifeline, "生命线", "点击画布放置对象生命线 (Lifeline)", IconLifeline, "#722ED1", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "消息调用", "从源生命线拖拽至目标生命线发送同步/异步消息", IconFlow, "#1677FF", activeTool)
            ],
            DiagramKind.UmlStatechart =>
            [
                Item(CanvasToolMode.PlaceUmlInitial, "初始状态", "放置状态图实心黑圆起始点", IconStart, "#262626", activeTool),
                Item(CanvasToolMode.PlaceUmlState, "业务状态", "放置状态图圆角状态节点", IconRoundedRect, "#13C2C2", activeTool),
                Item(CanvasToolMode.PlaceUmlFinal, "终止状态", "放置状态图牛眼圆终止节点", IconEnd, "#FF4D4F", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "状态转换", "拖拽建立状态间触发转换线 (Transition)", IconFlow, "#1677FF", activeTool)
            ],
            DiagramKind.XmlSchema =>
            [
                Item(CanvasToolMode.PlaceXsmElement, "XML 元素", "放置 XSD Element 元素节点", IconXml, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceXsmComplexType, "复合类型", "放置 XSD ComplexType 复合类型节点", IconClass, "#722ED1", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "类型引用", "拖拽建立元素到复合类型的引用连线", IconFlow, "#722ED1", activeTool)
            ],
            DiagramKind.EnterpriseArchitecture =>
            [
                Item(CanvasToolMode.PlaceEamNode, "架构节点", "点击画布放置企业架构分层组件节点", IconLayer, "#1677FF", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "架构支撑", "拖拽建立业务/应用/数据/技术跨层支撑链路", IconFlow, "#52C41A", activeTool)
            ],
            DiagramKind.UmlActivity =>
            [
                Item(CanvasToolMode.PlaceUmlInitial, "起始点", "放置活动图起始节点", IconStart, "#262626", activeTool),
                Item(CanvasToolMode.PlaceUmlActivity, "活动动作", "点击画布放置活动动作节点 (Action)", IconRoundedRect, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceUmlFinal, "终止点", "放置活动图终止节点", IconEnd, "#FF4D4F", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "控制流", "拖拽建立活动转换连线", IconFlow, "#1677FF", activeTool)
            ],
            DiagramKind.UmlComponent =>
            [
                Item(CanvasToolMode.PlaceUmlComponent, "系统组件", "放置带双端口的 UML 组件框 (Component)", IconClass, "#2F54EB", activeTool),
                Item(CanvasToolMode.PlacePackage, "子系统包", "放置子系统容器包", IconPackage, "#D48806", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "接口依赖", "拖拽建立组件接口提供/依赖连线", IconFlow, "#13C2C2", activeTool)
            ],
            DiagramKind.UmlDeployment =>
            [
                Item(CanvasToolMode.PlaceUmlNode, "部署节点", "放置三维服务器/容器节点立方体 (Node)", IconLayer, "#13C2C2", activeTool),
                Item(CanvasToolMode.PlaceUmlComponent, "部署制品", "放置部署在节点中的组件或服务", IconClass, "#2F54EB", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "通信路径", "拖拽建立节点间网络通信路径", IconFlow, "#1677FF", activeTool)
            ],
            DiagramKind.DataMovement =>
            [
                Item(CanvasToolMode.PlaceDmmSource, "数据源 (Source)", "放置 ETL 上游数据源节点", IconResource, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceDmmTransform, "清洗转换", "放置数据清洗/关联/聚合算子", IconProcedure, "#FA8C16", activeTool),
                Item(CanvasToolMode.PlaceDmmTarget, "目标数仓", "放置目标数据仓库/数据集市节点", IconResource, "#52C41A", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "数据流管道", "拖拽建立 ETL 数据血缘流向", IconFlow, "#13C2C2", activeTool)
            ],
            DiagramKind.FreeModel =>
            [
                Item(CanvasToolMode.PlaceArea, "主题分区", "放置自由模型分组区域框", IconArea, "#52C41A", activeTool),
                Item(CanvasToolMode.PlacePackage, "模块包", "放置模块文件夹框", IconPackage, "#D48806", activeTool),
                Item(CanvasToolMode.ConnectNoteLink, "自由连线", "拖拽连接任意两个自由图元", IconNoteLink, "#1677FF", activeTool)
            ],
            DiagramKind.ProjectDependency =>
            [
                Item(CanvasToolMode.PlacePackage, "项目分组", "放置多模型项目分组框", IconPackage, "#D48806", activeTool),
                Item(CanvasToolMode.ConnectGeneric, "依赖连线", "拖拽建立多模型文档上下游血缘依赖", IconFlow, "#1677FF", activeTool)
            ],
            _ =>
            [
                Item(CanvasToolMode.PlacePackage, "包 (Package)", "点击画布放置物理模型包容器", IconPackage, "#D48806", activeTool),
                Item(CanvasToolMode.PlaceArea, "分区 (Area)", "点击画布放置物理表主题分区框", IconArea, "#FAAD14", activeTool),
                Item(CanvasToolMode.PlaceTable, "物理表 (Table)", "点击画布精确坐标放置新物理表（连续放置，右键/Esc 结束）", IconTable, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceView, "视图 (View)", "点击画布放置物理数据库视图", IconView, "#13C2C2", activeTool),
                Item(CanvasToolMode.ConnectReference, "外键引用", "从子表按住拖拽至父表自动迁移列并创建外键 (Reference)", IconReference, "#1677FF", activeTool),
                Item(CanvasToolMode.PlaceProcedure, "存储过程", "放置存储过程说明卡片并注册到模型", IconProcedure, "#FA8C16", activeTool)
            ]
        };
    }

    /// <summary>
    /// 创建单个工具箱按钮视图模型并标记其激活态。
    /// </summary>
    /// <param name="mode">工具模式。</param>
    /// <param name="title">标题。</param>
    /// <param name="tooltip">提示。</param>
    /// <param name="iconPath">SVG 路径。</param>
    /// <param name="accent">强调色。</param>
    /// <param name="activeTool">当前活动工具。</param>
    /// <returns>配置完成的工具箱按钮模型。</returns>
    private static ToolboxItemViewModel Item(
        CanvasToolMode mode,
        string title,
        string tooltip,
        string iconPath,
        string accent,
        CanvasToolMode activeTool)
    {
        return new ToolboxItemViewModel(mode, title, tooltip, iconPath, accent)
        {
            IsActive = mode == activeTool
        };
    }
}
