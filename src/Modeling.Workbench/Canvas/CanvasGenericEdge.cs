using Modeling.Domain.Shared;

namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示通用多模型连线在画布中的渲染快照（支持 CDM M:N/1:N、LDM 关系、BPM 控制流/资源流、UML 继承/实现/聚合/组合/依赖及项目依赖）。
/// </summary>
public sealed class CanvasGenericEdge
{
    /// <summary>该图符实际起点和终点的 ER 基数；无 ER 语义的连线为空。</summary>
    public (CardinalityKind Source, CardinalityKind Target)? ErEndpoints { get; set; }

    /// <summary>是否按 ER 正交规整与障碍避让规则计算走线（包含概念/逻辑关系线及继承线）。</summary>
    public bool UsesErRouting { get; set; }

    /// <summary>起点图符是否为 ISA 继承枢纽三角形，用于将画布端点头尾贴合到三角形斜边。</summary>
    public bool SourceIsInheritanceHub { get; set; }

    /// <summary>终点图符是否为 ISA 继承枢纽三角形，用于将画布端点头尾贴合到三角形斜边。</summary>
    public bool TargetIsInheritanceHub { get; set; }

    /// <summary>同一对实体图符之间的零基布线序号与总数，仅 ER 自动走线使用，默认值表示单条线。</summary>
    internal (int Index, int Count) ParallelLane { get; set; }

    /// <summary>
    /// 初始化通用连线渲染快照。
    /// </summary>
    public CanvasGenericEdge()
    {
    }

    /// <summary>
    /// 获取或设置连线符号稳定标识。
    /// </summary>
    public string SymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置底层关系对象稳定标识。
    /// </summary>
    public string ModelRelationId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置起点节点符号稳定标识。
    /// </summary>
    public string SourceSymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置终点节点符号稳定标识。
    /// </summary>
    public string TargetSymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置连线语义样式（决定实线/虚线及箭头/空心三角/菱形形状）。
    /// </summary>
    public string StyleKind { get; set; } = "Association";

    /// <summary>原生时序消息是否绘制为虚线，其他关系为空。</summary>
    public bool? SequenceMessageDashed { get; set; }

    /// <summary>
    /// 获取或设置中点标签文本（关系名或流程条件）。
    /// </summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置起点端基数或多重性标签。
    /// </summary>
    public string SourceCardinality { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置终点端基数或多重性标签。
    /// </summary>
    public string TargetCardinality { get; set; } = string.Empty;

    /// <summary>当前图纸中该连线的实际路径，导入图纸时保留源文件布局。</summary>
    public IReadOnlyList<Modeling.Domain.Diagrams.DiagramPoint> BendPoints { get; set; } = [];

    /// <summary>
    /// 获取或设置连线在起点符号上的精确连接锚点坐标；为空时使用自动路由。
    /// </summary>
    public Modeling.Domain.Diagrams.DiagramPoint? SourceAnchor { get; set; }

    /// <summary>
    /// 获取或设置连线在终点符号上的精确连接锚点坐标；为空时使用自动路由。
    /// </summary>
    public Modeling.Domain.Diagrams.DiagramPoint? TargetAnchor { get; set; }

    /// <summary>
    /// 获取或设置当前连线是否被选中。
    /// </summary>
    public bool IsSelected { get; set; }
}
