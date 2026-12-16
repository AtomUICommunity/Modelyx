using Avalonia;
using Avalonia.Media;
using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.Canvas;

public sealed partial class DiagramCanvasControl
{
    /// <summary>时序图交互与组合片段边界的画布绑定属性。</summary>
    public static readonly StyledProperty<IReadOnlyList<DiagramSequenceFrame>?> SequenceFramesProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, IReadOnlyList<DiagramSequenceFrame>?>(nameof(SequenceFrames));

    /// <summary>当前图纸中的原生时序图框，作为可见背景而不妨碍选择内部消息。</summary>
    public IReadOnlyList<DiagramSequenceFrame>? SequenceFrames
    {
        get => GetValue(SequenceFramesProperty);
        set => SetValue(SequenceFramesProperty, value);
    }

    /// <summary>计算缩放和打印需要考虑的完整生命线范围。</summary>
    /// <param name="shape">当前时序对象或通用图元。</param>
    /// <param name="head">图元头部的矩形。</param>
    /// <returns>包含时序线段在内的图元边界。</returns>
    private static Rect MeasureSequenceLifeline(CanvasShapeNode shape, Rect head) =>
        shape.SequenceLifelineEndOffset is { } extent
            ? new Rect(head.X, head.Y, head.Width, Math.Max(head.Height, extent))
            : head;

    /// <summary>绘制交互外框、组合片段运算符及条件。内部透明以保留跨生命线的消息。</summary>
    /// <param name="context">目标画布或打印页。</param>
    /// <param name="frames">原生图框，保留导入的坐标和尺寸。</param>
    /// <param name="dark">是否采用暗色画布。</param>
    /// <param name="monochrome">是否采用打印黑白模式。</param>
    private static void DrawSequenceFrames(DrawingContext context, IReadOnlyList<DiagramSequenceFrame> frames, bool dark, bool monochrome)
    {
        var background = new SolidColorBrush(dark && !monochrome ? Color.Parse("#1E293B") : Color.Parse("#EFF5FF"));
        var foreground = new SolidColorBrush(dark && !monochrome ? Color.Parse("#E2E8F0") : Color.Parse("#17263E"));
        foreach (var frame in frames.OrderByDescending(frame => frame.IsInteraction))
        {
            Color color = monochrome ? Colors.Black : Color.Parse(frame.IsInteraction
                ? (dark ? "#56617D" : "#98A9C5") : (dark ? "#9EB6E6" : "#526B9F"));
            var pen = new Pen(new SolidColorBrush(color), frame.IsInteraction ? 2 : 4);
            var rect = new Rect(frame.X, frame.Y, frame.Width, frame.Height);
            context.DrawRectangle(null, pen, rect);
            using var clip = context.PushClip(rect);
            var title = CreateText(frame.Title, 32, FontWeight.SemiBold, foreground, rect.Width - 20);
            double titleWidth = Math.Min(title.Width + 24, rect.Width);
            context.DrawRectangle(background, pen, new Rect(rect.X, rect.Y, titleWidth, title.Height + 12));
            context.DrawText(title, new Point(rect.X + 12, rect.Y + 6));
            if (!string.IsNullOrWhiteSpace(frame.Condition) && titleWidth + 20 < rect.Width)
            {
                var condition = CreateText($"[{frame.Condition}]", 29, FontWeight.Normal, foreground, rect.Width - titleWidth - 20);
                context.DrawText(condition, new Point(rect.X + titleWidth + 12, rect.Y + 8));
            }
        }
    }

    /// <summary>绘制时序消息，保留路由折点，并以虚线区分源文件绘制的返回消息。</summary>
    /// <param name="context">目标画布或打印页。</param>
    /// <param name="edge">包含消息文字和选中状态的快照。</param>
    /// <param name="points">原图记录的起点、折点和终点。</param>
    /// <param name="dashed">原消息线使用虚线。</param>
    /// <param name="dark">是否使用暗色画布。</param>
    /// <param name="printing">是否正在打印，打印时不高亮选中。</param>
    /// <param name="monochrome">是否采用黑白打印。</param>
    private static void DrawSequenceMessage(DrawingContext context, CanvasGenericEdge edge, IReadOnlyList<Point> points,
        bool dashed, bool dark, bool printing, bool monochrome)
    {
        Color color = monochrome ? Colors.Black : edge.IsSelected && !printing ? Color.Parse("#1677FF")
            : dark ? Color.Parse("#ADC5EF") : Color.Parse("#536FA6");
        var lineBrush = new SolidColorBrush(color);
        var pen = new Pen(lineBrush, edge.IsSelected && !printing ? 5.0 : 3.4, dashed ? new DashStyle([4, 2], 0) : null);
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(points[0], isFilled: false);
            foreach (var point in points.Skip(1)) path.LineTo(point);
            path.EndFigure(false);
        }
        context.DrawGeometry(null, pen, geometry);
        DrawArrowHead(context, points[^2], points[^1], color, open: dashed, scale: 2.8);

        if (string.IsNullOrWhiteSpace(edge.Label)) return;
        var labelBrush = new SolidColorBrush(dark && !monochrome ? Color.Parse("#E2E8F0") : Color.Parse("#111827"));
        // 自调用采用最宽的水平线段摆放文字，避免标签落在转折的竖线上。
        var segment = points.Zip(points.Skip(1)).MaxBy(pair => Math.Abs(pair.First.X - pair.Second.X));
        double segmentWidth = Math.Abs(segment.First.X - segment.Second.X);
        var label = CreateText(edge.Label, 34, FontWeight.Normal, labelBrush, Math.Max(640, segmentWidth - 18));
        var mid = new Point((segment.First.X + segment.Second.X) / 2, Math.Min(segment.First.Y, segment.Second.Y));
        // 短消息的完整标题可以越过线段右端，左侧仍对齐在线段范围内。
        double left = Math.Max(Math.Min(segment.First.X, segment.Second.X), mid.X - label.Width / 2);
        context.DrawText(label, new Point(left, mid.Y - label.Height - 4));
    }
}
