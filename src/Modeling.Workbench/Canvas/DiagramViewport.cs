using Avalonia;

namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示图纸坐标与视口坐标之间的变换，供渲染、命中测试及视图导航共同使用。
/// </summary>
/// <param name="Zoom">画布每单位图纸坐标对应的视口逻辑像素数。</param>
/// <param name="Offset">图纸原点相对于视口左上角的平移量，单位为视口逻辑像素。</param>
public readonly record struct DiagramViewport(double Zoom, Vector Offset)
{
    /// <summary>获取空图与初始视图使用的 100% 缩放和左上边距。</summary>
    public static DiagramViewport Initial => new(1, new Vector(16, 16));

    /// <summary>每级手动缩放的倍率，使用倒数缩小可以回到原倍率。</summary>
    public const double ZoomStep = 1.15;

    /// <summary>
    /// 限制可用的缩放值，防止异常输入损坏逆变换，允许大模型进入较小的全图比例。
    /// </summary>
    /// <param name="zoom">待应用的缩放值。</param>
    /// <returns>位于 0.01% 至 250% 的缩放值。</returns>
    public static double NormalizeZoom(double zoom) => double.IsFinite(zoom) ? Math.Clamp(zoom, 0.0001, 2.5) : 1.0;

    /// <summary>
    /// 计算能完整容纳图纸内容的视图，使用等比缩放并给内容四周保留留白。
    /// </summary>
    /// <param name="content">图纸坐标中的实际渲染范围。空图显示初始视图。</param>
    /// <param name="viewSize">画布控件已经布局的可用逻辑尺寸。</param>
    /// <returns>全图视图，最多放大至 100%。</returns>
    public static DiagramViewport Fit(Rect? content, Size viewSize)
    {
        if (content is not { Width: > 0, Height: > 0 } bounds || viewSize.Width <= 0 || viewSize.Height <= 0)
        {
            return Initial;
        }

        // 较小的视口按比例缩减留白，始终保留正数的可用范围。
        double padding = Math.Min(28, Math.Min(viewSize.Width, viewSize.Height) / 8);
        double zoom = NormalizeZoom(Math.Min(1, Math.Min((viewSize.Width - 2 * padding) / bounds.Width,
            (viewSize.Height - 2 * padding) / bounds.Height)));
        return new DiagramViewport(zoom, default).Center(bounds.Center, viewSize);
    }

    /// <summary>以可阅读的比例在时序图顶部打开长图，后续完整范围仍可用全图命令查看。</summary>
    /// <param name="content">时序图的完整范围，包含生命线和组合片段。</param>
    /// <param name="viewSize">画布可用的逻辑尺寸。</param>
    /// <returns>将时序图头部移到可见区域的缩放及平移。</returns>
    internal static DiagramViewport ShowSequenceStart(Rect? content, Size viewSize)
    {
        if (content is not { Width: > 0, Height: > 0 } bounds || viewSize.Width <= 0 || viewSize.Height <= 0)
            return Initial;

        double padding = Math.Min(28, Math.Min(viewSize.Width, viewSize.Height) / 8);
        double zoom = Math.Clamp((viewSize.Width - 2 * padding) / bounds.Width, .33, 1);
        double marginX = Math.Max(padding, (viewSize.Width - bounds.Width * zoom) / 2);
        return new DiagramViewport(zoom, new Vector(marginX - bounds.X * zoom, padding - bounds.Y * zoom));
    }

    /// <summary>
    /// 将指定图纸坐标移到视口中央，保持原缩放倍率。
    /// </summary>
    /// <param name="diagramPoint">需要居中的图纸坐标。</param>
    /// <param name="viewSize">视口逻辑尺寸。</param>
    /// <returns>平移后的视图。</returns>
    public DiagramViewport Center(Point diagramPoint, Size viewSize) =>
        this with { Offset = new Vector(viewSize.Width / 2 - diagramPoint.X * Zoom, viewSize.Height / 2 - diagramPoint.Y * Zoom) };

    /// <summary>
    /// 围绕一个视口锚点缩放，使锚点下原有的图纸坐标保持不动。
    /// </summary>
    /// <param name="newZoom">缩放后的倍率。</param>
    /// <param name="anchor">视口坐标，通常是指针位置或视口中心。</param>
    /// <returns>应用缩放和对应平移后的视图。</returns>
    public DiagramViewport ZoomAt(double newZoom, Point anchor)
    {
        double zoom = NormalizeZoom(newZoom);
        Point diagramPoint = ToDiagram(anchor);
        return new DiagramViewport(zoom, new Vector(anchor.X - diagramPoint.X * zoom, anchor.Y - diagramPoint.Y * zoom));
    }

    /// <summary>
    /// 将视口内选框的图纸区域等比占满可用空间，保留少量边距并将框选中心居中。
    /// </summary>
    /// <param name="selection">选框的视口坐标矩形。超出视口的部分会被裁剪。</param>
    /// <param name="viewSize">可用的视口尺寸。</param>
    /// <returns>框选后的视图。无有效选框或视口时保留当前视图。</returns>
    public DiagramViewport ZoomToRegion(Rect selection, Size viewSize)
    {
        if (viewSize.Width <= 0 || viewSize.Height <= 0)
        {
            return this;
        }

        Rect region = selection.Intersect(new Rect(viewSize));
        if (region.Width <= 0 || region.Height <= 0)
        {
            return this;
        }

        double padding = Math.Min(12, Math.Min(viewSize.Width, viewSize.Height) / 8);
        double zoom = NormalizeZoom(Zoom * Math.Min((viewSize.Width - 2 * padding) / region.Width,
            (viewSize.Height - 2 * padding) / region.Height));
        return new DiagramViewport(zoom, default).Center(ToDiagram(region.Center), viewSize);
    }

    /// <summary>
    /// 将视口坐标还原为图纸坐标，以相同的变换处理选中和拖动。
    /// </summary>
    /// <param name="viewPoint">相对于视口左上角的坐标。</param>
    /// <returns>相应的图纸坐标。</returns>
    public Point ToDiagram(Point viewPoint) => new((viewPoint.X - Offset.X) / Zoom, (viewPoint.Y - Offset.Y) / Zoom);

    /// <summary>
    /// 将图纸坐标换算到当前视口。
    /// </summary>
    /// <param name="diagramPoint">图纸世界坐标。</param>
    /// <returns>相应的视口坐标。</returns>
    public Point ToView(Point diagramPoint) => new(diagramPoint.X * Zoom + Offset.X, diagramPoint.Y * Zoom + Offset.Y);
}
