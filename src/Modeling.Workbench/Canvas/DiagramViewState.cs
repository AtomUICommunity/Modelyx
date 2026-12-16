using Avalonia;

namespace Modeling.Workbench.Canvas;

/// <summary>表示一次可回访的视口状态。</summary>
/// <param name="Viewport">已应用的图纸缩放与平移。</param>
/// <param name="FitsToWindow">回访时是否按当前窗口尺寸重新适配全图或分页范围。</param>
/// <param name="PageRegion">当前聚焦的打印页范围。非分页视图为空。</param>
public readonly record struct DiagramViewState(DiagramViewport Viewport, bool FitsToWindow, Rect? PageRegion = null)
{
    /// <summary>时序图的起始视图使用宽度计算比例，并从图纸顶部开始浏览。</summary>
    internal bool StartsAtTop { get; init; }
}
