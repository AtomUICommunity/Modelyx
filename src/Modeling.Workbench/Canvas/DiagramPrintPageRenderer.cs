using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace Modeling.Workbench.Canvas;

/// <summary>绘制打印单页、可打印区域和装框标记，供预览与文件输出共用。</summary>
internal static class DiagramPrintPageRenderer
{
    private static readonly IPen FramePen = new Pen(Brushes.Black, 1);
    private static readonly IPen GuidePen = new Pen(new SolidColorBrush(Color.Parse("#8595AB")), 1, DashStyle.Dash);

    /// <summary>将指定打印页画进等比例纸面并裁剪跨页内容。</summary>
    /// <param name="context">纸张绘图上下文。</param>
    /// <param name="preview">当前图纸、分页和打印选项的快照。</param>
    /// <param name="page">要绘制的页码。</param>
    /// <param name="paper">视口或导出位图中对应的物理纸张范围。</param>
    /// <param name="showGuide">是否在未选择打印边框时显示预览用虚线。</param>
    public static void DrawSheet(DrawingContext context, DiagramPrintPreviewState preview, int page, Rect paper, bool showGuide)
    {
        DiagramPrintPlan plan = preview.Plan;
        double scale = paper.Width / plan.PaperSize.Width;
        Rect area = new(paper.X + plan.PrintableArea.X * scale, paper.Y + plan.PrintableArea.Y * scale,
            plan.PrintableArea.Width * scale, plan.PrintableArea.Height * scale);
        context.FillRectangle(Brushes.White, paper);
        DrawDiagram(context, preview, plan.GetPage(page), area);
        if (preview.ShowFrame || showGuide)
        {
            context.DrawRectangle(null, preview.ShowFrame ? FramePen : GuidePen, area);
        }

        if (preview.ShowCorners)
        {
            double markLength = Math.Min(0.018 * paper.Width, 0.018 * paper.Height);
            DrawCorner(context, area.TopLeft, -markLength, -markLength);
            DrawCorner(context, area.TopRight, markLength, -markLength);
            DrawCorner(context, area.BottomLeft, -markLength, markLength);
            DrawCorner(context, area.BottomRight, markLength, markLength);
        }

        if (preview.PageText is { } pageText)
        {
            (string header, string footer) = pageText.Format(plan, page);
            DrawPageText(context, header, new Rect(area.X, paper.Top, area.Width, area.Top - paper.Top), scale);
            DrawPageText(context, footer, new Rect(area.X, area.Bottom, area.Width, paper.Bottom - area.Bottom), scale);
        }
    }

    /// <summary>将打印文字居中放在相应的纸张留白内，超出时在该区域裁剪。</summary>
    /// <param name="context">目标纸面的绘图上下文。</param>
    /// <param name="value">已经展开变量的页眉或页脚。</param>
    /// <param name="band">上下图纸边界和纸张边缘围成的区域。</param>
    /// <param name="scale">从千分之一英寸到绘图坐标的比例。</param>
    private static void DrawPageText(DrawingContext context, string value, Rect band, double scale)
    {
        if (string.IsNullOrWhiteSpace(value) || band.Height < 1 || band.Width < 1)
        {
            return;
        }

        const double fontSizeInPaperUnits = 10 * 1000.0 / 72;
        var text = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default,
            Math.Min(fontSizeInPaperUnits * scale, band.Height * 0.75), Brushes.Black)
        {
            MaxTextWidth = band.Width,
            MaxTextHeight = band.Height,
            TextAlignment = TextAlignment.Center,
            Trimming = TextTrimming.CharacterEllipsis
        };
        using (context.PushClip(band))
            context.DrawText(text, new Point(band.X, band.Y + (band.Height - text.Height) / 2));
    }

    /// <summary>裁剪并投影图纸到某页或所有页面的屏幕范围。</summary>
    /// <param name="context">目标绘图上下文。</param>
    /// <param name="preview">包含待绘制图形和颜色选项的快照。</param>
    /// <param name="world">图纸坐标中的目标范围。</param>
    /// <param name="area">输出坐标中的可打印区域。</param>
    public static void DrawDiagram(DrawingContext context, DiagramPrintPreviewState preview, Rect world, Rect area)
    {
        double scale = area.Width / world.Width;
        Matrix transform = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(area.X - world.X * scale, area.Y - world.Y * scale);
        var index = preview.Nodes.ToDictionary(node => node.SymbolId, StringComparer.Ordinal);
        using (context.PushClip(area))
        using (context.PushTransform(transform))
            DiagramCanvasControl.DrawSymbols(context, preview.Nodes, preview.Edges, index, dark: false,
                printing: true, selectedOnly: preview.SelectedOnly, monochrome: preview.Monochrome, preferences: preview.DisplayPreferences,
                shapes: preview.ShapeNodes, genericEdges: preview.GenericEdges, sequenceFrames: preview.SequenceFrames);
    }

    /// <summary>在可打印区域的角点画出两条朝向纸边的裁切线。</summary>
    /// <param name="context">纸张绘图上下文。</param>
    /// <param name="corner">可打印区域的角点。</param>
    /// <param name="horizontal">水平带方向的线长。</param>
    /// <param name="vertical">垂直带方向的线长。</param>
    private static void DrawCorner(DrawingContext context, Point corner, double horizontal, double vertical)
    {
        context.DrawLine(FramePen, corner, corner + new Vector(horizontal, 0));
        context.DrawLine(FramePen, corner, corner + new Vector(0, vertical));
    }
}
