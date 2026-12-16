namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据模型（PDM）中的数据库序列对象（Sequence），用于 Oracle、PostgreSQL、SQL Server、DB2 与 SAP HANA 序列生成。
/// </summary>
public sealed class DatabaseSequence
{
    /// <summary>初始化数据库序列实例。</summary>
    public DatabaseSequence()
    {
    }

    /// <summary>获取或设置序列全局稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置所属数据库架构名。</summary>
    public string Schema { get; set; } = "dbo";

    /// <summary>获取或设置序列物理名称。</summary>
    public string Name { get; set; } = "SEQ_Default";

    /// <summary>获取或设置起始值。</summary>
    public long StartWith { get; set; } = 1;

    /// <summary>获取或设置每次递增步长。</summary>
    public long IncrementBy { get; set; } = 1;

    /// <summary>获取或设置可选最小值。</summary>
    public long? MinValue { get; set; }

    /// <summary>获取或设置可选最大值。</summary>
    public long? MaxValue { get; set; }

    /// <summary>获取或设置达到极值时是否循环。</summary>
    public bool IsCycle { get; set; }

    /// <summary>获取或设置序列业务注释。</summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>创建当前序列对象的深拷贝。</summary>
    /// <returns>独立的序列副本。</returns>
    public DatabaseSequence Clone()
    {
        return new DatabaseSequence
        {
            Id = Id,
            Schema = Schema,
            Name = Name,
            StartWith = StartWith,
            IncrementBy = IncrementBy,
            MinValue = MinValue,
            MaxValue = MaxValue,
            IsCycle = IsCycle,
            Comment = Comment
        };
    }
}
