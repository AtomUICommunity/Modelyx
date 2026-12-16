using Avalonia.Media;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示全局 <c>Ctrl+K</c> 快捷命令与对象速搜面板中的单个可执行结果条目。
/// </summary>
public sealed class QuickCommandPaletteItem
{
    /// <summary>
    /// 初始化速搜结果条目。
    /// </summary>
    /// <param name="title">条目主标题（表名、列名、图纸名、主题名或命令名）。</param>
    /// <param name="subtitle">条目副标题或说明。</param>
    /// <param name="category">分组徽章文本（表 / 列 / 图纸 / 视图 / 实体 / 流程 / 类 / 主题 / 命令）。</param>
    /// <param name="badgeHex">分组徽章背景十六进制颜色。</param>
    /// <param name="actionKey">执行分发键（Table / Column / Symbol / Diagram / Theme / Command）。</param>
    /// <param name="targetId">目标对象标识、主题枚举名或命令键。</param>
    public QuickCommandPaletteItem(
        string title,
        string subtitle,
        string category,
        string badgeHex,
        string actionKey,
        string targetId)
    {
        Title = title;
        Subtitle = subtitle;
        Category = category;
        BadgeBrush = new SolidColorBrush(Color.Parse(badgeHex));
        ActionKey = actionKey;
        TargetId = targetId;
    }

    /// <summary>获取条目主标题。</summary>
    public string Title { get; }

    /// <summary>获取条目副标题说明。</summary>
    public string Subtitle { get; }

    /// <summary>获取分组徽章短标签。</summary>
    public string Category { get; }

    /// <summary>获取分组徽章背景画刷。</summary>
    public IBrush BadgeBrush { get; }

    /// <summary>获取执行动作类别键。</summary>
    public string ActionKey { get; }

    /// <summary>获取动作目标对象标识或命令参数。</summary>
    public string TargetId { get; }
}
