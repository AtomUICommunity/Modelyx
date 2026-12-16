namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示左侧模型资源浏览器中的单个对象检索条目（表、外键、图纸或逻辑实体）。
/// </summary>
public sealed class ExplorerItemViewModel
{
    /// <summary>
    /// 初始化资源浏览器条目。
    /// </summary>
    public ExplorerItemViewModel()
    {
    }

    /// <summary>
    /// 获取或设置关联领域对象的稳定标识。
    /// </summary>
    public string ObjectId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置对象类型标签（例如 <c>Table</c>、<c>ForeignKey</c>、<c>Diagram</c>、<c>LogicalEntity</c>）。
    /// </summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置对象类别徽章文本（如“表”、“外键”、“图纸”、“实体”）。
    /// </summary>
    public string BadgeText { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置 Ant Design 标签配色名（如 <c>blue</c>、<c>purple</c>、<c>cyan</c>、<c>orange</c>）。
    /// </summary>
    public string BadgeColor { get; set; } = "blue";

    /// <summary>
    /// 获取或设置条目主标题（通常为中文显示名）。
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置条目副标题（数据库限定编码或关系摘要）。
    /// </summary>
    public string Subtitle { get; set; } = string.Empty;
}
