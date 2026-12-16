namespace Modeling.Domain.Validation;

/// <summary>
/// 表示在模型文档中持久化的单条 F4 Check Model 规则覆写配置（启用状态、严重等级与自动修正开关）。
/// </summary>
public sealed class PersistedCheckRuleOverride
{
    /// <summary>
    /// 初始化规则覆写配置实例。
    /// </summary>
    public PersistedCheckRuleOverride()
    {
    }

    /// <summary>
    /// 获取或设置校验规则代码（例如 <c>MDL001</c>、<c>MDL033</c>）。
    /// </summary>
    public string RuleCode { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置是否启用该规则。
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// 获取或设置自定义严重等级（<c>Error</c>、<c>Warning</c> 或 <c>Info</c>）。
    /// </summary>
    public string Severity { get; set; } = "Error";

    /// <summary>
    /// 获取或设置是否启用自动修正（若规则支持）。
    /// </summary>
    public bool AutoCorrect { get; set; }

    /// <summary>
    /// 创建当前规则覆写配置的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public PersistedCheckRuleOverride Clone()
    {
        return new PersistedCheckRuleOverride
        {
            RuleCode = RuleCode,
            IsEnabled = IsEnabled,
            Severity = Severity,
            AutoCorrect = AutoCorrect
        };
    }
}
