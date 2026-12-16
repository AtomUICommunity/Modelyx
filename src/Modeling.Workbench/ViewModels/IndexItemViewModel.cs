namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示右侧属性面板中单条物理索引定义的展示视图项。
/// </summary>
public sealed class IndexItemViewModel
{
    /// <summary>
    /// 初始化物理索引视图项。
    /// </summary>
    public IndexItemViewModel()
    {
    }

    /// <summary>
    /// 获取或设置物理索引稳定标识。
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置索引名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置是否为唯一索引。
    /// </summary>
    public bool IsUnique { get; set; }

    /// <summary>
    /// 获取或设置唯一性徽章文本。
    /// </summary>
    public string KindLabel { get; set; } = "INDEX";

    /// <summary>
    /// 获取或设置索引列及排序方向摘要（如 <c>CustomerId ASC, CreatedAt DESC</c>）。
    /// </summary>
    public string ColumnsSummary { get; set; } = string.Empty;
}
