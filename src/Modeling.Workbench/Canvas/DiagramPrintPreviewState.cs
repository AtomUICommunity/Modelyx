using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.Canvas;

/// <summary>打印预览控件使用的完整快照。</summary>
/// <param name="Plan">纸张和图纸的分页换算。</param>
/// <param name="Selection">待打印页集合。</param>
/// <param name="Page">当前查看页码。</param>
/// <param name="Nodes">用来绘制各页的节点快照。</param>
/// <param name="Edges">用来绘制各页的关系快照。</param>
/// <param name="SelectedOnly">是否仅预览选中符号。</param>
/// <param name="Monochrome">是否使用黑白打印模式。</param>
/// <param name="ShowFrame">是否预览打印边框。</param>
/// <param name="ShowCorners">是否绘制裁切角线。</param>
/// <param name="ShowDetail">是否放大为当前单页。</param>
public sealed record DiagramPrintPreviewState(DiagramPrintPlan Plan, DiagramPrintSelection Selection, int Page,
    IReadOnlyList<CanvasTableNode> Nodes, IReadOnlyList<CanvasForeignKeyEdge> Edges,
    bool SelectedOnly, bool Monochrome, bool ShowFrame, bool ShowCorners, bool ShowDetail)
{
    /// <summary>获取本次预览使用的页眉、页脚与页码变量，未设置时为空。</summary>
    public DiagramPrintPageText? PageText { get; init; }

    /// <summary>打开预览时捕获的图纸关系记法和走线设置，缩放及分页时共用。</summary>
    public DiagramDisplayPreferences DisplayPreferences { get; init; } = new();

    /// <summary>概念实体、逻辑实体等模型节点的打印快照。</summary>
    public IReadOnlyList<CanvasShapeNode> ShapeNodes { get; init; } = [];

    /// <summary>概念、逻辑模型关系的打印快照。</summary>
    public IReadOnlyList<CanvasGenericEdge> GenericEdges { get; init; } = [];

    /// <summary>打印预览打开时捕获的原生时序图框。</summary>
    public IReadOnlyList<DiagramSequenceFrame> SequenceFrames { get; init; } = [];
}
