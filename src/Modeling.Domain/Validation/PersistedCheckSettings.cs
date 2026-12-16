namespace Modeling.Domain.Validation;

/// <summary>
/// 表示保存在模型文档中的 F4 Check Model 参数集（对应 Save/Load Check Parameters）。
/// </summary>
public sealed class PersistedCheckSettings
{
    /// <summary>
    /// 初始化检查参数集实例。
    /// </summary>
    public PersistedCheckSettings()
    {
    }

    /// <summary>
    /// 获取或设置是否仅检查当前选中的对象集合。
    /// </summary>
    public bool SelectedObjectsOnly { get; set; }

    /// <summary>
    /// 获取或设置在生成数据库 DDL 前是否执行强制错误级拦截。
    /// </summary>
    public bool BlockGenerationOnError { get; set; } = true;

    /// <summary>
    /// 获取或设置按规则代码保存的自定义覆写列表。
    /// </summary>
    public List<PersistedCheckRuleOverride> RuleOverrides { get; set; } = [];

    /// <summary>
    /// 创建当前检查参数集的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public PersistedCheckSettings Clone()
    {
        return new PersistedCheckSettings
        {
            SelectedObjectsOnly = SelectedObjectsOnly,
            BlockGenerationOnError = BlockGenerationOnError,
            RuleOverrides = RuleOverrides.Select(r => r.Clone()).ToList()
        };
    }
}
