namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据表上的数据库触发器定义（Trigger），对应 PDM 触发器模板机制。
/// </summary>
public sealed class DatabaseTrigger
{
    /// <summary>
    /// 初始化数据库触发器实例。
    /// </summary>
    public DatabaseTrigger()
    {
    }

    /// <summary>
    /// 获取或设置触发器的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置触发器所附着目标物理表的稳定标识。
    /// </summary>
    public string TableId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置触发器名称（例如 <c>TR_Orders_Audit</c>）。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置触发时机（例如 <c>AFTER</c>、<c>BEFORE</c>、<c>INSTEAD OF</c>）。
    /// </summary>
    public string Timing { get; set; } = "AFTER";

    /// <summary>
    /// 获取或设置触发事件（例如 <c>INSERT</c>、<c>UPDATE</c>、<c>DELETE</c> 或 <c>INSERT, UPDATE</c>）。
    /// </summary>
    public string Event { get; set; } = "INSERT, UPDATE";

    /// <summary>
    /// 获取或设置触发器执行体 SQL 语句。
    /// </summary>
    public string BodySql { get; set; } = "-- 在此编写触发器业务逻辑";

    /// <summary>
    /// 获取或设置触发器说明注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前触发器对象的深拷贝副本。
    /// </summary>
    /// <returns>独立触发器副本。</returns>
    public DatabaseTrigger Clone()
    {
        return new DatabaseTrigger
        {
            Id = Id,
            TableId = TableId,
            Name = Name,
            Timing = Timing,
            Event = Event,
            BodySql = BodySql,
            Comment = Comment
        };
    }
}
