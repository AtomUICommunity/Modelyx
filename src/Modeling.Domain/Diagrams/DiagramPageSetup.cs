namespace Modeling.Domain.Diagrams;

/// <summary>保存图纸随模型携带的纸张尺寸、打印边距、页分隔线和打印文字模板。</summary>
/// <param name="PaperWidth">按照已选方向保存的纸张宽度，单位为千分之一英寸。缺省时为空。</param>
/// <param name="PaperHeight">按照已选方向保存的纸张高度，单位为千分之一英寸。缺省时为空。</param>
/// <param name="IsLandscape">是否为横向纸张。源图纸省略方向时为空。</param>
/// <param name="Margins">打印页边距。源图纸省略边距时为空。</param>
/// <param name="ShowPageDelimiters">图纸是否显示页分隔线。沿用默认值时为空。</param>
public sealed record DiagramPageSetup(int? PaperWidth, int? PaperHeight, bool? IsLandscape,
    DiagramPageMargins? Margins, bool? ShowPageDelimiters)
{
    /// <summary>导入时，PDM 原始坐标每单位换算成的画布长度。</summary>
    public const double DiagramUnitsPerPdmCoordinate = 0.032;

    /// <summary>获取图纸缺省的 A4 纵向纸张与四周约 25 毫米页边距。</summary>
    public static DiagramPageSetup Default { get; } = new(8268, 11693, false, new DiagramPageMargins(984, 984, 984, 984), false);

    /// <summary>获取页眉的原始文字和变量。缺省时不输出页眉。</summary>
    public string? HeaderTemplate { get; init; }

    /// <summary>获取页脚的原始文字和变量。缺省时不输出页脚。</summary>
    public string? FooterTemplate { get; init; }

    /// <summary>获取页眉或页脚引用当前页时使用的格式，缺省时采用普通页码。</summary>
    public string? PageNumberTemplate { get; init; }

    /// <summary>检查纸张大小及边距完整，且扣除边距后的两边均保留正长度。</summary>
    /// <returns>纸张存在可打印区域时为 <c>true</c>。</returns>
    public bool HasPrintableArea() => PaperWidth is > 0 && PaperHeight is > 0
        && Margins is { Left: >= 0, Top: >= 0, Right: >= 0, Bottom: >= 0 } margins
        && (long)margins.Left + margins.Right < PaperWidth.Value
        && (long)margins.Top + margins.Bottom < PaperHeight.Value;

    /// <summary>填充历史文档省略的纸张尺寸、方向和边距，保留已明确设置的值。</summary>
    /// <param name="stored">历史文件或图纸保存的页面设置，允许为空。</param>
    /// <returns>供页面编辑和预览显示的有效默认设置。</returns>
    public static DiagramPageSetup ResolveDefaults(DiagramPageSetup? stored)
    {
        if (stored is null)
        {
            return Default;
        }

        bool landscape = stored.IsLandscape ?? stored.PaperWidth > stored.PaperHeight;
        return stored with
        {
            PaperWidth = stored.PaperWidth is > 0 ? stored.PaperWidth : landscape ? Default.PaperHeight : Default.PaperWidth,
            PaperHeight = stored.PaperHeight is > 0 ? stored.PaperHeight : landscape ? Default.PaperWidth : Default.PaperHeight,
            IsLandscape = landscape,
            Margins = stored.Margins ?? Default.Margins,
            ShowPageDelimiters = stored.ShowPageDelimiters ?? Default.ShowPageDelimiters
        };
    }
}
