namespace Modeling.Application.Commands;

/// <summary>
/// 描述删除一张物理表之前分析出的受影响对象清单，便于界面向用户明确展示级联清理范围。
/// </summary>
public sealed class TableDeletionImpact
{
    /// <summary>
    /// 初始化表删除影响分析结果。
    /// </summary>
    public TableDeletionImpact()
    {
    }

    /// <summary>
    /// 获取或设置待删除表的稳定标识。
    /// </summary>
    public string TableId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置待删除表的显示名称与编码摘要。
    /// </summary>
    public string TableLabel { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置将被级联移除的外键约束名称列表（包含该表作为父表或子表参与的全部外键）。
    /// </summary>
    public List<string> AffectedForeignKeys { get; set; } = [];

    /// <summary>
    /// 获取或设置将被同步移除的跨图纸表图形符号描述列表（格式如“图纸名 / 符号标识”）。
    /// </summary>
    public List<string> AffectedSymbols { get; set; } = [];

    /// <summary>
    /// 获取本次删除是否涉及关联外键或图纸符号的级联影响。
    /// </summary>
    public bool HasCascadeImpact => AffectedForeignKeys.Count > 0 || AffectedSymbols.Count > 0;
}
