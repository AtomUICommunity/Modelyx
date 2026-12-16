namespace Modeling.Domain.Physical;

/// <summary>
/// 表示外键关系中的单组父子列配对，多个配对按顺序组成复合外键映射。
/// </summary>
public sealed class ForeignKeyColumnPair
{
    /// <summary>
    /// 初始化外键列配对实例。
    /// </summary>
    public ForeignKeyColumnPair()
    {
    }

    /// <summary>
    /// 获取或设置被引用父表列的稳定标识。
    /// </summary>
    public string ParentColumnId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置发起引用的子表外键列稳定标识。
    /// </summary>
    public string ChildColumnId { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前外键列配对的深拷贝副本。
    /// </summary>
    /// <returns>与当前列配对一致的独立副本。</returns>
    public ForeignKeyColumnPair Clone()
    {
        return new ForeignKeyColumnPair
        {
            ParentColumnId = ParentColumnId,
            ChildColumnId = ChildColumnId
        };
    }
}
