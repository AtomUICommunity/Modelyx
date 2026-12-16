namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据模型中的数据库同义词对象（PDM Synonym），用于为目标表、视图或序列创建跨架构别名。
/// </summary>
public sealed class DatabaseSynonym
{
    /// <summary>
    /// 初始化数据库同义词实例。
    /// </summary>
    public DatabaseSynonym()
    {
    }

    /// <summary>
    /// 获取或设置同义词全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置同义词所属数据库架构（可为空）。
    /// </summary>
    public string Schema { get; set; } = "dbo";

    /// <summary>
    /// 获取或设置同义词名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置目标对象的限定名称（例如 <c>dbo.Orders</c> 或 <c>sales.v_orders</c>）。
    /// </summary>
    public string TargetObjectName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置同义词说明注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前数据库同义词的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public DatabaseSynonym Clone()
    {
        return new DatabaseSynonym
        {
            Id = Id,
            Schema = Schema,
            Name = Name,
            TargetObjectName = TargetObjectName,
            Comment = Comment
        };
    }
}
