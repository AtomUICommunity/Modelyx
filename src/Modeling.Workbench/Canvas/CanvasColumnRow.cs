namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示 ER 图纸画布中单张表卡片内的一行只读列渲染数据。
/// </summary>
public sealed class CanvasColumnRow
{
    /// <summary>
    /// 初始化画布列渲染行。
    /// </summary>
    public CanvasColumnRow()
    {
    }

    /// <summary>
    /// 获取或设置列稳定标识。
    /// </summary>
    public string ColumnId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置列编码名称。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置列显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置格式化后的逻辑类型摘要（如 <c>NVARCHAR(120)</c>、<c>DECIMAL(18,2)</c>）。
    /// </summary>
    public string TypeSummary { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该列是否为主键列。
    /// </summary>
    public bool IsPrimaryKey { get; set; }

    /// <summary>
    /// 获取或设置该列是否参与外键子列引用。
    /// </summary>
    public bool IsForeignKey { get; set; }

    /// <summary>
    /// 获取或设置该列是否为非空列（NOT NULL）。
    /// </summary>
    public bool IsNotNull { get; set; }
}
