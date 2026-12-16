using Avalonia;
using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.Canvas;

/// <summary>把打印纸张换算为画布中可导航的分页网格。</summary>
/// <param name="Origin">第一个打印页左上角在图纸坐标系中的位置。</param>
/// <param name="PageSize">扣除页边距后每页可打印的图纸尺寸。</param>
/// <param name="ShowDelimiters">普通画布视图是否显示页分隔线。</param>
public sealed record DiagramPageLayout(Point Origin, Size PageSize, bool ShowDelimiters)
{
    // 源文件样例实测每英寸约为 7200 个符号坐标单位，另有两侧打印设备的留白。
    private const double CoordinateUnitsPerThousandthInch = 7.2;
    private const int ReferencePrinterInset = 212;
    private const double DiagramWorkspaceHalfExtent = 900_000 * DiagramPageSetup.DiagramUnitsPerPdmCoordinate;

    /// <summary>图纸坐标与打印纸张的比例。纸张每单位为千分之一英寸。</summary>
    internal const double DiagramUnitsPerPaperUnit = CoordinateUnitsPerThousandthInch * DiagramPageSetup.DiagramUnitsPerPdmCoordinate;

    /// <summary>获取未保存页设置时使用的 A4 纵向网格。</summary>
    public static DiagramPageLayout Default { get; } = FromDiagram(null, null);

    /// <summary>读取纸张方向和可打印范围，为缺省或无法使用的尺寸提供默认值。</summary>
    /// <param name="setup">图纸保存的纸张设置，可为空。</param>
    /// <param name="origin">导入时共享的坐标变换原点，可为空。</param>
    /// <returns>可用于在任何缩放比例定位打印页的网格。</returns>
    public static DiagramPageLayout FromDiagram(DiagramPageSetup? setup, DiagramPoint? origin)
    {
        DiagramPageSetup resolved = DiagramPageSetup.ResolveDefaults(setup);
        int width = resolved.PaperWidth!.Value;
        int height = resolved.PaperHeight!.Value;
        DiagramPageMargins margins = resolved.Margins!;
        double printableWidth = PrintableLength(width, margins.Left, margins.Right);
        double printableHeight = PrintableLength(height, margins.Top, margins.Bottom);
        Point firstPageCenter = origin is not null && double.IsFinite(origin.X) && double.IsFinite(origin.Y)
            ? new Point(origin.X, origin.Y)
            : default;
        // 源文件图纸的坐标零点位于起始页中央，向两侧延续完整的打印页。
        Point topLeft = new(firstPageCenter.X - printableWidth / 2, firstPageCenter.Y - printableHeight / 2);

        return new DiagramPageLayout(topLeft, new Size(printableWidth, printableHeight), resolved.ShowPageDelimiters == true);
    }

    /// <summary>将给定坐标定位到它所属的打印页面。</summary>
    /// <param name="point">当前视口中央所对应的图纸坐标。</param>
    /// <returns>包含该坐标的整页矩形。</returns>
    public Rect PageAt(Point point)
    {
        double column = Math.Floor(PageIndex(point.X, Origin.X, PageSize.Width));
        double row = Math.Floor(PageIndex(point.Y, Origin.Y, PageSize.Height));
        return new Rect(Origin.X + column * PageSize.Width, Origin.Y + row * PageSize.Height, PageSize.Width, PageSize.Height);
    }

    /// <summary>取得包含全部可见符号及连线的最小整页范围。</summary>
    /// <param name="content">图纸实际内容的边界。空图时为空。</param>
    /// <returns>图形所占的完整打印范围。空图返回起始页。</returns>
    public Rect UsedPages(Rect? content) => content is { Width: > 0, Height: > 0 } symbols
        ? RoundOutToPages(symbols)
        : new Rect(Origin, PageSize);

    /// <summary>取得整个可分页画布，包含空白页和超出源文件默认范围的工作台符号。</summary>
    /// <param name="content">需要纳入的图纸内容边界。为空时返回固定的分页画布范围。</param>
    /// <returns>按整页扩展的全部打印页范围。</returns>
    public Rect AllPages(Rect? content)
    {
        Point center = new Rect(Origin, PageSize).Center;
        var workspace = new Rect(center.X - DiagramWorkspaceHalfExtent, center.Y - DiagramWorkspaceHalfExtent,
            2 * DiagramWorkspaceHalfExtent, 2 * DiagramWorkspaceHalfExtent);
        return RoundOutToPages(content is { Width: > 0, Height: > 0 } symbols ? workspace.Union(symbols) : workspace);
    }

    /// <summary>让范围的四条边分别向外靠齐至最近的页分隔线。</summary>
    /// <param name="bounds">需要完整保留的图纸坐标范围。</param>
    /// <returns>包含输入范围的完整页面边界。</returns>
    private Rect RoundOutToPages(Rect bounds)
    {
        Point topLeft = PageAt(bounds.TopLeft).TopLeft;
        // 右边缘和下边缘若恰好落在分隔线上，不因此划入相邻空页。
        double right = Origin.X + Math.Ceiling(PageIndex(bounds.Right, Origin.X, PageSize.Width)) * PageSize.Width;
        double bottom = Origin.Y + Math.Ceiling(PageIndex(bounds.Bottom, Origin.Y, PageSize.Height)) * PageSize.Height;
        return new Rect(topLeft, new Point(right, bottom));
    }

    /// <summary>将图纸坐标换成分页索引，消除页边界上可忽略的浮点误差。</summary>
    /// <param name="coordinate">该轴上的图纸坐标。</param>
    /// <param name="origin">该轴的分页原点。</param>
    /// <param name="size">该轴上的单页长度。</param>
    /// <returns>以页面计量的位置。</returns>
    private static double PageIndex(double coordinate, double origin, double size)
    {
        double index = (coordinate - origin) / size;
        double boundary = Math.Round(index);
        return Math.Abs(index - boundary) < 1e-9 ? boundary : index;
    }

    /// <summary>计算单个方向上可打印的图纸长度。</summary>
    /// <param name="paperLength">该方向的纸张尺寸，单位为千分之一英寸。</param>
    /// <param name="leadingMargin">起始侧页边距。</param>
    /// <param name="trailingMargin">结束侧页边距。</param>
    /// <returns>有效的可打印长度。超过纸张的边距按无边距处理。</returns>
    private static double PrintableLength(int paperLength, int leadingMargin, int trailingMargin)
    {
        double printable = (double)paperLength - Math.Max(0, leadingMargin) - Math.Max(0, trailingMargin);
        double usable = printable > 0 ? printable : paperLength;
        if (usable > 2 * ReferencePrinterInset)
        {
            usable -= 2 * ReferencePrinterInset;
        }
        return usable * DiagramUnitsPerPaperUnit;
    }
}
