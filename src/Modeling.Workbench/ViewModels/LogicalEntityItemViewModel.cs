namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示逻辑数据模型（LDM）面板中的单个逻辑实体展示视图项。
/// </summary>
public sealed class LogicalEntityItemViewModel
{
    /// <summary>
    /// 初始化逻辑实体视图项。
    /// </summary>
    public LogicalEntityItemViewModel()
    {
    }

    /// <summary>
    /// 获取或设置逻辑实体稳定标识。
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置逻辑实体显示名。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置逻辑实体编码。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置属性列表摘要文本。
    /// </summary>
    public string AttributesSummary { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置对应物理表溯源状态描述。
    /// </summary>
    public string TraceSummary { get; set; } = string.Empty;
}
