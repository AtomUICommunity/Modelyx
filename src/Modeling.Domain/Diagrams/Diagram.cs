namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示数据建模文档中的一张可视化图纸，支持 PDM、LDM、CDM、BPM 业务流程图、OOM UML 类图与多模型项目依赖图。
/// 所有图形符号坐标均独立于底层领域对象存储。
/// </summary>
public sealed class Diagram
{
    /// <summary>
    /// 初始化建模图纸实例。
    /// </summary>
    public Diagram()
    {
    }

    /// <summary>
    /// 获取或设置图纸的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置图纸页签的显示名称。
    /// </summary>
    public string Name { get; set; } = "主物理图纸";

    /// <summary>源文件图纸代码，保留源文件的大小写；新建图纸可留空，导出物理模型时由名称生成。</summary>
    public string? Code { get; set; }

    /// <summary>
    /// 获取或设置图纸对应的模型记法类别（物理 ER、逻辑 ER、概念 CDM、业务流程 BPM、UML 类图或项目依赖图）。
    /// </summary>
    public DiagramKind Kind { get; set; } = DiagramKind.PhysicalEr;

    /// <summary>
    /// 获取或设置图纸说明描述。
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置图纸所属 包名称（用于打印页眉变量展开）。
    /// </summary>
    public string? PackageName { get; set; }

    /// <summary>图纸所属源文件模型包的对象标识。</summary>
    public string? PackageId { get; set; }

    /// <summary>
    /// 获取或设置图纸独立的打印纸张尺寸、方向、页边距与页眉页脚模板配置。
    /// </summary>
    public DiagramPageSetup? PageSetup { get; set; }

    /// <summary>
    /// 获取或设置导入或排版时的打印网格原点坐标。
    /// </summary>
    public DiagramPoint? PageOrigin { get; set; }

    /// <summary>
    /// 获取或设置当前图纸的显示偏好配置（字段类型/可空性/Name-Code 切换/分页线/鹰眼/连线路由风格）。
    /// </summary>
    public DiagramDisplayPreferences DisplayPreferences { get; set; } = new();

    /// <summary>
    /// 获取或设置画布当前缩放倍率（范围 0.25~3.0，默认 1.0）。
    /// </summary>
    public double Zoom { get; set; } = 1.0;

    /// <summary>
    /// 获取或设置画布视口水平平移偏移量（逻辑像素）。
    /// </summary>
    public double PanX { get; set; }

    /// <summary>
    /// 获取或设置画布视口垂直平移偏移量（逻辑像素）。
    /// </summary>
    public double PanY { get; set; }

    /// <summary>
    /// 获取或设置本图纸上摆放的 PDM 物理表图形符号列表。
    /// </summary>
    public List<TableSymbol> TableSymbols { get; set; } = [];

    /// <summary>
    /// 获取或设置本图纸上呈现的 PDM 外键连线符号列表。
    /// </summary>
    public List<ForeignKeySymbol> ForeignKeySymbols { get; set; } = [];

    /// <summary>
    /// 获取或设置本图纸上摆放的通用多模型节点符号列表（用于 CDM 实体、LDM 实体、PDM 视图、BPM 流程节点、OOM 类与项目文档）。
    /// </summary>
    public List<DiagramNodeSymbol> NodeSymbols { get; set; } = [];

    /// <summary>
    /// 获取或设置本图纸上呈现的通用多模型连线符号列表（用于 CDM/LDM 关系与继承、BPM 流程流转、UML 关系及项目依赖）。
    /// </summary>
    public List<DiagramEdgeSymbol> EdgeSymbols { get; set; } = [];

    /// <summary>导入的时序图交互外框及组合片段，以原有坐标保存。</summary>
    public List<DiagramSequenceFrame> SequenceFrames { get; set; } = [];

    /// <summary>
    /// 获取或设置本图纸上的自由符号与批注元素列表（Note、Title、Package、Area、矩形、椭圆、线条等）。
    /// </summary>
    public List<DiagramAnnotation> Annotations { get; set; } = [];

    /// <summary>
    /// 获取或设置本图纸上的批注虚线连接线列表（NoteLink）。
    /// </summary>
    public List<NoteLinkSymbol> NoteLinks { get; set; } = [];

    /// <summary>
    /// 获取当前图纸中摆放的总节点符号数量（表符号、通用节点符号与批注自由符号之和）。
    /// </summary>
    public int TotalNodeCount => TableSymbols.Count + NodeSymbols.Count + Annotations.Count;

    /// <summary>业务流程、编排、会话三类图纸的原生类型。</summary>
    public string? BpmDiagramType { get; set; }

    /// <summary>原生图纸类别，例如企业架构中的组织图、城市规划图或时间线。</summary>
    public string? NativeDiagramType { get; set; }

    /// <summary>源文件 BPM 图纸所属的包、复合活动、编排任务或会话。</summary>
    public string? BpmOwnerId { get; set; }

    /// <summary>
    /// 创建当前图纸及其全部图形符号的深拷贝副本。
    /// </summary>
    /// <returns>独立于原实例的图纸深拷贝。</returns>
    public Diagram Clone()
    {
        return new Diagram
        {
            BpmDiagramType = BpmDiagramType,
            NativeDiagramType = NativeDiagramType,
            BpmOwnerId = BpmOwnerId,
            Id = Id,
            Name = Name,
            Code = Code,
            Kind = Kind,
            Description = Description,
            PackageName = PackageName,
            PackageId = PackageId,
            PageSetup = PageSetup,
            PageOrigin = PageOrigin?.Clone(),
            DisplayPreferences = (DisplayPreferences ?? new DiagramDisplayPreferences()).Clone(),
            Zoom = Zoom,
            PanX = PanX,
            PanY = PanY,
            TableSymbols = TableSymbols.Select(symbol => symbol.Clone()).ToList(),
            ForeignKeySymbols = ForeignKeySymbols.Select(symbol => symbol.Clone()).ToList(),
            NodeSymbols = NodeSymbols.Select(symbol => symbol.Clone()).ToList(),
            EdgeSymbols = EdgeSymbols.Select(symbol => symbol.Clone()).ToList(),
            SequenceFrames = [.. SequenceFrames],
            Annotations = Annotations.Select(annotation => annotation.Clone()).ToList(),
            NoteLinks = NoteLinks.Select(link => link.Clone()).ToList()
        };
    }
}
