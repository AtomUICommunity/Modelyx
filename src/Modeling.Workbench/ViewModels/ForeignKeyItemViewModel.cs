namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示外键约束在列表与属性面板中的展示视图项。
/// </summary>
public sealed class ForeignKeyItemViewModel
{
    /// <summary>
    /// 初始化外键展示视图项。
    /// </summary>
    public ForeignKeyItemViewModel()
    {
    }

    /// <summary>
    /// 获取或设置外键稳定标识。
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置数据库外键约束名。
    /// </summary>
    public string ConstraintName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置外键业务显示名。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置子表到父表的关系路径摘要（如 <c>OrderItems(TenantId, OrderId) → Orders(TenantId, OrderId)</c>）。
    /// </summary>
    public string RelationSummary { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置更新与删除规则摘要。
    /// </summary>
    public string ActionsSummary { get; set; } = string.Empty;
}
