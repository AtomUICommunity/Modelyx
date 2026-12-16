using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示右侧属性面板“列管理”列表中的单列展示与编辑视图项。
/// </summary>
public sealed class ColumnItemViewModel
{
    /// <summary>
    /// 初始化列视图项。
    /// </summary>
    public ColumnItemViewModel()
    {
    }

    /// <summary>
    /// 获取或设置列稳定标识。
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置列业务显示名。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置列数据库物理标识符。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置列逻辑数据类型。
    /// </summary>
    public LogicalDataType LogicalType { get; set; }

    /// <summary>
    /// 获取或设置可选长度参数。
    /// </summary>
    public int? Length { get; set; }

    /// <summary>
    /// 获取或设置可选精度参数。
    /// </summary>
    public int? Precision { get; set; }

    /// <summary>
    /// 获取或设置可选小数位参数。
    /// </summary>
    public int? Scale { get; set; }

    /// <summary>
    /// 获取或设置是否允许 NULL。
    /// </summary>
    public bool IsNullable { get; set; }

    /// <summary>
    /// 获取或设置是否为自增列。
    /// </summary>
    public bool IsIdentity { get; set; }

    /// <summary>
    /// 获取或设置是否属于主键列。
    /// </summary>
    public bool IsPrimaryKey { get; set; }

    /// <summary>
    /// 获取或设置默认值表达式。
    /// </summary>
    public string? DefaultValue { get; set; }

    /// <summary>
    /// 获取或设置列注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取用于在列表中展示的格式化类型与约束摘要。
    /// </summary>
    public string TypeBadge { get; set; } = string.Empty;

    /// <summary>
    /// 获取主键/非空/自增属性组合标记文本。
    /// </summary>
    public string FlagsText { get; set; } = string.Empty;
}
