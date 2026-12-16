namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示右侧属性面板中单条候选键约束（主键或唯一约束）的展示视图项。
/// </summary>
public sealed class KeyItemViewModel
{
    /// <summary>
    /// 初始化键约束视图项。
    /// </summary>
    public KeyItemViewModel()
    {
    }

    /// <summary>
    /// 获取或设置键稳定标识。
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置键约束名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该键是否为主键约束。
    /// </summary>
    public bool IsPrimary { get; set; }

    /// <summary>
    /// 获取或设置键类别徽章文本（PK 或 UQ）。
    /// </summary>
    public string KindLabel { get; set; } = "PK";

    /// <summary>
    /// 获取或设置徽章颜色名。
    /// </summary>
    public string BadgeColor { get; set; } = "gold";

    /// <summary>
    /// 获取或设置有序键列编码拼接文本（如 <c>TenantId, OrderId</c>）。
    /// </summary>
    public string ColumnsSummary { get; set; } = string.Empty;
}
