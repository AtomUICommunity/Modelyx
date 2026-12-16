using Avalonia;
using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.Canvas;

/// <summary>保存打印预览使用的页网格、纸张尺寸和页面坐标换算。</summary>
/// <param name="Grid">图纸坐标下包含待打印内容及整页边界的矩形。</param>
/// <param name="PageSize">每页覆盖的图纸坐标范围，包含打印比例。</param>
/// <param name="PaperSize">纸张物理尺寸，单位为千分之一英寸。</param>
/// <param name="PrintableArea">纸张上对应图纸页边界的可打印区域。</param>
/// <param name="Columns">打印网格的横向页数。</param>
/// <param name="Rows">打印网格的纵向页数。</param>
/// <param name="Scale">纸上内容的倍率，1 代表 100%。</param>
public sealed record DiagramPrintPlan(Rect Grid, Size PageSize, Size PaperSize, Rect PrintableArea, int Columns, int Rows, double Scale)
{
    /// <summary>获取按从左到右、从上到下排列后的总页数。</summary>
    public int PageCount => Columns * Rows;

    /// <summary>生成打印页布局，使用实际图形范围而非全图工作区的空白页。</summary>
    /// <param name="setup">完整且已通过验证的页面设置。</param>
    /// <param name="origin">活动图纸的分页原点。</param>
    /// <param name="content">准备打印的图形与连线范围，空图时为空。</param>
    /// <param name="scalePercent">固定打印比例，单位为百分比。</param>
    /// <param name="fitTo">可选的最大横向及纵向页数。启用时按可容纳的比例缩小。</param>
    /// <param name="center">固定比例下是否让图形在所覆盖的页面内居中。</param>
    /// <returns>可分页的预览计划，非法尺寸或不可表示的超大页数返回空。</returns>
    public static DiagramPrintPlan? Create(DiagramPageSetup setup, DiagramPoint? origin, Rect? content,
        int scalePercent, (int Columns, int Rows)? fitTo, bool center)
    {
        if (!setup.HasPrintableArea() || scalePercent <= 0 || fitTo is { Columns: <= 0 } or { Rows: <= 0 })
        {
            return null;
        }

        DiagramPageLayout initial = DiagramPageLayout.FromDiagram(setup, origin);
        Rect anchorPage = new(initial.Origin, initial.PageSize);
        Rect? symbols = content is { Width: > 0, Height: > 0 } ? content : null;
        double scale = scalePercent / 100.0;
        if (fitTo is { } limit)
        {
            scale = symbols is Rect box
                ? Math.Min(1, Math.Min(initial.PageSize.Width * limit.Columns / box.Width, initial.PageSize.Height * limit.Rows / box.Height))
                : 1;
        }

        Size page = new(initial.PageSize.Width / scale, initial.PageSize.Height / scale);
        Point start = fitTo.HasValue && symbols is Rect fitted
            ? fitted.TopLeft
            : new Point(anchorPage.Center.X - page.Width / 2, anchorPage.Center.Y - page.Height / 2);
        Rect grid = new DiagramPageLayout(start, page, false).UsedPages(symbols);
        double columns = Math.Round(grid.Width / page.Width);
        double rows = Math.Round(grid.Height / page.Height);
        if (columns < 1 || rows < 1 || !double.IsFinite(columns * rows) || columns * rows > int.MaxValue)
        {
            return null;
        }

        if (fitTo is null && center && symbols is Rect centerOn)
        {
            grid = new Rect(centerOn.Center.X - grid.Width / 2, centerOn.Center.Y - grid.Height / 2, grid.Width, grid.Height);
        }

        Size paper = new(setup.PaperWidth!.Value, setup.PaperHeight!.Value);
        DiagramPageMargins margins = setup.Margins!;
        double printableWidth = initial.PageSize.Width / DiagramPageLayout.DiagramUnitsPerPaperUnit;
        double printableHeight = initial.PageSize.Height / DiagramPageLayout.DiagramUnitsPerPaperUnit;
        double insetX = (paper.Width - margins.Left - margins.Right - printableWidth) / 2;
        double insetY = (paper.Height - margins.Top - margins.Bottom - printableHeight) / 2;
        var printable = new Rect(margins.Left + insetX, margins.Top + insetY, printableWidth, printableHeight);
        return new DiagramPrintPlan(grid, page, paper, printable, (int)columns, (int)rows, scale);
    }

    /// <summary>获取指定页码的图纸坐标范围。</summary>
    /// <param name="pageNumber">从 1 开始的页码，越界时靠齐首末页。</param>
    /// <returns>指定页的完整可打印区域。</returns>
    public Rect GetPage(int pageNumber)
    {
        int index = Math.Clamp(pageNumber, 1, PageCount) - 1;
        return new Rect(Grid.X + index % Columns * PageSize.Width,
            Grid.Y + index / Columns * PageSize.Height, PageSize.Width, PageSize.Height);
    }
}
