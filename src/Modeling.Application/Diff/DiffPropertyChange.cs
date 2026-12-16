namespace Modeling.Application.Diff;

/// <summary>
/// 表示单个差异对象下属的属性级细粒度变更条目（如某列的逻辑类型、长度、可空性或表注释变化）。
/// </summary>
public sealed class DiffPropertyChange
{
    /// <summary>
    /// 初始化属性级差异条目实例。
    /// </summary>
    public DiffPropertyChange()
    {
    }

    /// <summary>
    /// 初始化带初始值的属性级差异条目实例。
    /// </summary>
    /// <param name="propertyPath">属性路径（例如 <c>Column[OrderNo].Length</c> 或 <c>Table.Comment</c>）。</param>
    /// <param name="currentValue">当前模型中的原值。</param>
    /// <param name="incomingValue">来源模型中的新值。</param>
    /// <param name="isSelected">是否默认勾选合并该属性变更。</param>
    public DiffPropertyChange(string propertyPath, string currentValue, string incomingValue, bool isSelected = true)
    {
        PropertyPath = propertyPath;
        CurrentValue = currentValue;
        IncomingValue = incomingValue;
        IsSelected = isSelected;
    }

    /// <summary>
    /// 获取或设置发生变更的属性路径。
    /// </summary>
    public string PropertyPath { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置当前模型中的旧值文本。
    /// </summary>
    public string CurrentValue { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置来源模型中的新值文本。
    /// </summary>
    public string IncomingValue { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置用户是否勾选应用该属性级变更。
    /// </summary>
    public bool IsSelected { get; set; } = true;
}
