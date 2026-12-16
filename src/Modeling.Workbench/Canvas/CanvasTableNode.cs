namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示 ER 图纸画布中单张表图形符号的视图渲染快照，与底层领域表保持解耦。
/// </summary>
public sealed class CanvasTableNode
{
    /// <summary>
    /// 初始化画布表节点快照。
    /// </summary>
    public CanvasTableNode()
    {
    }

    /// <summary>
    /// 获取或设置表图形符号稳定标识。
    /// </summary>
    public string SymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置绑定的领域表稳定标识。
    /// </summary>
    public string TableId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置表显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置表数据库限定编码（如 <c>dbo.Orders</c>）。
    /// </summary>
    public string QualifiedCode { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置节点左上角水平坐标（逻辑像素）。
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// 获取或设置节点左上角垂直坐标（逻辑像素）。
    /// </summary>
    public double Y { get; set; }

    /// <summary>
    /// 获取或设置节点卡片宽度（逻辑像素）。
    /// </summary>
    public double Width { get; set; } = 252;

    /// <summary>
    /// 获取或设置节点卡片高度（逻辑像素）。
    /// </summary>
    public double Height { get; set; } = 152;

    /// <summary>
    /// 获取或设置卡片顶部标题强调色（十六进制颜色字符串）。
    /// </summary>
    public string AccentColor { get; set; } = "#1677FF";

    /// <summary>
    /// 获取或设置该节点当前是否处于选中高亮状态。
    /// </summary>
    public bool IsSelected { get; set; }

    /// <summary>
    /// 获取或设置表内待绘制的列行集合。
    /// </summary>
    public List<CanvasColumnRow> Columns { get; set; } = [];
}
