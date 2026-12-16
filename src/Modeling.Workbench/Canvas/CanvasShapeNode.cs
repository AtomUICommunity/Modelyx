using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示非物理表图元（CDM 概念实体、LDM 逻辑实体、PDM 视图、BPM 流程图节点、OOM UML 三段式类框及项目文档节点）在画布中的通用渲染快照。
/// </summary>
public sealed class CanvasShapeNode
{
    /// <summary>
    /// 初始化通用画布图形节点快照。
    /// </summary>
    public CanvasShapeNode()
    {
    }

    /// <summary>
    /// 获取或设置图形符号稳定标识。
    /// </summary>
    public string SymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置绑定的底层领域对象稳定标识。
    /// </summary>
    public string ModelObjectId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置图形形状与记法种类。
    /// </summary>
    public DiagramSymbolKind Kind { get; set; } = DiagramSymbolKind.ConceptualEntity;

    /// <summary>
    /// 获取或设置可选顶部构造型标注（如 <c>«interface»</c>、<c>«VIEW»</c>、<c>«CDM»</c>）。
    /// </summary>
    public string Stereotype { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置主标题文本。
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置副标题文本（编码、角色或命名空间）。
    /// </summary>
    public string Subtitle { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置主体第一分区的普通文本行（如 UML 属性列表或视图 SQL 摘要）。
    /// </summary>
    public List<string> SectionOneLines { get; set; } = [];

    /// <summary>CDM、LDM 实体的结构化属性行。其他图元使用普通文本分区，此属性为空。</summary>
    public IReadOnlyList<CanvasEntityAttributeRow>? EntityAttributeRows { get; set; }

    /// <summary>
    /// 获取或设置主体第二分区文本行（仅 UML 类图等三段式图元使用，展示方法操作签名）。
    /// </summary>
    public List<string> SectionTwoLines { get; set; } = [];

    /// <summary>
    /// 获取或设置左上角 X 坐标（逻辑像素）。
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// 获取或设置左上角 Y 坐标（逻辑像素）。
    /// </summary>
    public double Y { get; set; }

    /// <summary>
    /// 获取或设置节点宽度（逻辑像素）。
    /// </summary>
    public double Width { get; set; } = 240;

    /// <summary>
    /// 获取或设置节点高度（逻辑像素）。
    /// </summary>
    public double Height { get; set; } = 128;

    /// <summary>原生时序图生命线终点相对对象框顶部的距离，单位为图纸逻辑像素。</summary>
    public double? SequenceLifelineEndOffset { get; set; }

    /// <summary>
    /// 获取或设置主题强调色（十六进制颜色字符串）。
    /// </summary>
    public string AccentColor { get; set; } = "#1677FF";

    /// <summary>
    /// 获取或设置当前节点是否处于选中状态。
    /// </summary>
    public bool IsSelected { get; set; }

    /// <summary>生成去除选中光晕及可选强调色的打印副本，沿用本次快照的属性行。</summary>
    internal CanvasShapeNode ForPrint(bool monochrome)
    {
        var copy = (CanvasShapeNode)MemberwiseClone();
        copy.IsSelected = false;
        if (monochrome) copy.AccentColor = "#1F2937";
        return copy;
    }
}
