namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理表级的检查约束（CHECK Constraint）。
/// </summary>
public sealed class CheckConstraint
{
    /// <summary>初始化表检查约束实例。</summary>
    public CheckConstraint()
    {
    }

    /// <summary>获取或设置检查约束全局稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置检查约束名称（如 <c>CK_Orders_TotalAmount</c>）。</summary>
    public string Name { get; set; } = "CK_Table_Rule";

    /// <summary>获取或设置 SQL 布尔检查表达式（如 <c>TotalAmount &gt;= 0</c>）。</summary>
    public string Expression { get; set; } = string.Empty;

    /// <summary>获取或设置约束业务说明。</summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>创建当前检查约束的深拷贝。</summary>
    /// <returns>独立副本。</returns>
    public CheckConstraint Clone()
    {
        return new CheckConstraint
        {
            Id = Id,
            Name = Name,
            Expression = Expression,
            Comment = Comment
        };
    }
}
