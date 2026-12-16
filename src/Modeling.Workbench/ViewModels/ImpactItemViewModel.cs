namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示“模型转换与影响分析”面板中的单条跨模型血缘/影响分析展示项。
/// </summary>
public sealed class ImpactItemViewModel
{
    /// <summary>
    /// 初始化影响分析视图项。
    /// </summary>
    public ImpactItemViewModel()
    {
    }

    /// <summary>
    /// 获取或设置影响方向标签（上游来源 / 下游派生 / 直接引用 / 流程关联 / 图纸符号）。
    /// </summary>
    public string Direction { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置方向对应的 Ant Design 标签配色。
    /// </summary>
    public string DirectionColor { get; set; } = "blue";

    /// <summary>
    /// 获取或设置所属模型层（CDM / LDM / PDM / BPM / OOM）。
    /// </summary>
    public string ModelLayer { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置受影响对象标题。
    /// </summary>
    public string ObjectTitle { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置依赖关系详细说明。
    /// </summary>
    public string RelationDetail { get; set; } = string.Empty;
}
