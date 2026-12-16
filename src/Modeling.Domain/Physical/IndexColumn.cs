using Modeling.Domain.Shared;

namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理索引中的单个索引列条目，包含列稳定标识与排序方向。
/// </summary>
public sealed class IndexColumn
{
    /// <summary>
    /// 初始化索引列条目实例。
    /// </summary>
    public IndexColumn()
    {
    }

    /// <summary>
    /// 获取或设置所引用列的稳定标识。
    /// </summary>
    public string ColumnId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该列在索引中的排序方向（升序或降序）。
    /// </summary>
    public IndexSortDirection Direction { get; set; } = IndexSortDirection.Ascending;

    /// <summary>
    /// 创建当前索引列条目的深拷贝副本。
    /// </summary>
    /// <returns>与当前条目一致的独立副本。</returns>
    public IndexColumn Clone()
    {
        return new IndexColumn
        {
            ColumnId = ColumnId,
            Direction = Direction
        };
    }
}
