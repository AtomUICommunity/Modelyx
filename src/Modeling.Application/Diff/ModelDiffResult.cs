namespace Modeling.Application.Diff;

/// <summary>
/// 表示一次完整模型差异比较的结果集合与统计汇总。
/// </summary>
public sealed class ModelDiffResult
{
    /// <summary>
    /// 初始化差异比较结果实例。
    /// </summary>
    public ModelDiffResult()
    {
    }

    /// <summary>
    /// 获取或设置本次比较使用的匹配策略。
    /// </summary>
    public DiffMatchStrategy Strategy { get; set; } = DiffMatchStrategy.ByStableId;

    /// <summary>
    /// 获取或设置来源模型或数据库快照的可读名称。
    /// </summary>
    public string SourceTitle { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置比较产出的有序差异条目集合。
    /// </summary>
    public List<ModelDiffItem> Items { get; set; } = [];

    /// <summary>
    /// 获取新增状态的条目数量。
    /// </summary>
    public int AddedCount => Items.Count(item => item.ChangeKind == DiffChangeKind.Added);

    /// <summary>
    /// 获取修改状态的条目数量。
    /// </summary>
    public int ModifiedCount => Items.Count(item => item.ChangeKind == DiffChangeKind.Modified);

    /// <summary>
    /// 获取删除状态的条目数量。
    /// </summary>
    public int RemovedCount => Items.Count(item => item.ChangeKind == DiffChangeKind.Removed);

    /// <summary>
    /// 获取待确认状态的条目数量。
    /// </summary>
    public int PendingCount => Items.Count(item => item.ChangeKind == DiffChangeKind.PendingConfirmation);
}
