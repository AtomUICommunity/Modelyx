using Modeling.Domain.Diagrams;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示 ER 图纸画布中一条外键关系的连线渲染快照。
/// </summary>
public sealed class CanvasForeignKeyEdge
{
    /// <summary>按该外键图符的实际方向排列的两端基数。</summary>
    public (CardinalityKind Source, CardinalityKind Target)? ErEndpoints { get; set; }

    /// <summary>
    /// 初始化画布外键连线快照。
    /// </summary>
    public CanvasForeignKeyEdge()
    {
    }

    /// <summary>
    /// 获取或设置连线符号稳定标识。
    /// </summary>
    public string SymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置绑定的外键对象稳定标识。
    /// </summary>
    public string ForeignKeyId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置起点（子表端）表符号稳定标识。
    /// </summary>
    public string SourceSymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置终点（父表端）表符号稳定标识。
    /// </summary>
    public string TargetSymbolId { get; set; } = string.Empty;

    /// <summary>同一对表符号之间的布线序号，仅用于自动布线，不写回模型。</summary>
    internal int ParallelIndex { get; set; }

    /// <summary>同一对表符号之间的连线数。只有一条时保持原有路径。</summary>
    internal int ParallelCount { get; set; } = 1;

    /// <summary>
    /// 获取或设置图纸坐标中的有序手工转折点，供绘制和命中测试共同使用。为空时自动布线。
    /// </summary>
    public IReadOnlyList<DiagramPoint> BendPoints { get; set; } = [];

    /// <summary>
    /// 获取或设置连线在子表符号上的精确连接锚点坐标；为空时使用卡片中心/自动路由。
    /// </summary>
    public DiagramPoint? SourceAnchor { get; set; }

    /// <summary>
    /// 获取或设置连线在父表符号上的精确连接锚点坐标；为空时使用卡片中心/自动路由。
    /// </summary>
    public DiagramPoint? TargetAnchor { get; set; }

    /// <summary>
    /// 获取或设置连线中点展示的约束名或关系标签。
    /// </summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置连线对应的配对列摘要（如 <c>TenantId, OrderId</c>）。
    /// </summary>
    public string PairsSummary { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该连线是否属于复合外键或循环外键，用于在画布中采用区分色调。
    /// </summary>
    public bool IsComposite { get; set; }

    /// <summary>
    /// 获取或设置该连线当前是否处于选中状态。
    /// </summary>
    public bool IsSelected { get; set; }
}
