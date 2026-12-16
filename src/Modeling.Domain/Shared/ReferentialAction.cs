namespace Modeling.Domain.Shared;

/// <summary>
/// 表示外键在父表发生更新或删除时的引用完整性动作规则。
/// </summary>
public enum ReferentialAction
{
    /// <summary>
    /// 不执行级联动作，若存在子表引用则由数据库拒绝修改。
    /// </summary>
    NoAction = 0,

    /// <summary>
    /// 级联同步更新或删除子表关联记录。
    /// </summary>
    Cascade = 1,

    /// <summary>
    /// 将子表外键列置为 NULL（要求外键列允许为空）。
    /// </summary>
    SetNull = 2,

    /// <summary>
    /// 将子表外键列重置为列默认值。
    /// </summary>
    SetDefault = 3,

    /// <summary>
    /// 严格限制父表变更，存在子表引用时立即拒绝。
    /// </summary>
    Restrict = 4
}
