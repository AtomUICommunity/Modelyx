namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示表对象在某张图纸上的图形符号实例。同一张物理表允许在多张图纸以及同一图纸内拥有多个独立符号。
/// </summary>
public sealed class TableSymbol
{
    /// <summary>
    /// 初始化表图形符号实例。
    /// </summary>
    public TableSymbol()
    {
    }

    /// <summary>
    /// 获取或设置图形符号自身的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置所绑定的领域表对象稳定标识（重命名表时该绑定保持有效）。
    /// </summary>
    public string TableId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置符号左上角在图纸画布上的水平位置（逻辑像素）。
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// 获取或设置符号左上角在图纸画布上的垂直位置（逻辑像素）。
    /// </summary>
    public double Y { get; set; }

    /// <summary>
    /// 获取或设置符号矩形宽度（逻辑像素，默认 240）。
    /// </summary>
    public double Width { get; set; } = 240;

    /// <summary>
    /// 获取或设置符号矩形高度（逻辑像素，默认 160；渲染时可按列数自适应扩展）。
    /// </summary>
    public double Height { get; set; } = 160;

    /// <summary>物理表在画布、打印和 SVG 上采用相同的最小尺寸和列行高。</summary>
    public static (double Width, double Height) DisplaySize(double width, double height, int columnCount) =>
        (Math.Max(220, width), Math.Max(height, 58 + Math.Max(1, columnCount) * 23));

    /// <summary>表因列数或最小宽度放大时，将原生绝对端点映射至同一相对位置。</summary>
    public DiagramPoint? DisplayAnchor(DiagramPoint? anchor, int columnCount)
    {
        if (anchor == null) return null;
        var size = DisplaySize(Width, Height, columnCount);
        return ManualRelationshipPath.Reframe(anchor, (X, Y, Width, Height), (X, Y, size.Width, size.Height));
    }

    /// <summary>
    /// 获取或设置符号顶部标题栏强调色（十六进制 RGB，如 <c>#1677FF</c>；为空时采用主题主色）。
    /// </summary>
    public string? AccentColor { get; set; }

    /// <summary>
    /// 获取或设置是否在图纸卡片中显示列数据类型。
    /// </summary>
    public bool ShowColumnTypes { get; set; } = true;

    /// <summary>
    /// 获取或设置是否在图纸卡片中显示列注释摘要。
    /// </summary>
    public bool ShowComments { get; set; }

    /// <summary>
    /// 获取或设置导入来源的原始图形符号标识，用于与 互操作诊断定位。
    /// </summary>
    public string? SourceSymbolId { get; set; }

    /// <summary>
    /// 创建当前表图形符号的深拷贝副本。
    /// </summary>
    /// <returns>位置、尺寸及绑定关系一致的独立符号副本。</returns>
    public TableSymbol Clone()
    {
        return new TableSymbol
        {
            Id = Id,
            TableId = TableId,
            X = X,
            Y = Y,
            Width = Width,
            Height = Height,
            AccentColor = AccentColor,
            ShowColumnTypes = ShowColumnTypes,
            ShowComments = ShowComments,
            SourceSymbolId = SourceSymbolId
        };
    }
}
