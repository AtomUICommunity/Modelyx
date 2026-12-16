using Modeling.Domain.Documents;

namespace Modeling.Application.Diff;

/// <summary>
/// 表示三方模型合并（Base + Ours + Theirs）的执行结果，包含自动合并后的文档、自动合并计数及待人工确认的并发冲突清单。
/// </summary>
public sealed class ThreeWayMergeResult
{
    /// <summary>初始化三方合并结果实例。</summary>
    public ThreeWayMergeResult()
    {
    }

    /// <summary>获取或设置合并后的目标模型文档。</summary>
    public ModelDocument MergedDocument { get; set; } = new();

    /// <summary>获取或设置无冲突自动合并成功的变更条数。</summary>
    public int AutoMergedCount { get; set; }

    /// <summary>获取或设置检出的并发冲突列表。</summary>
    public List<ThreeWayMergeConflict> Conflicts { get; set; } = [];

    /// <summary>获取当前合并结果是否存在冲突。</summary>
    public bool HasConflicts => Conflicts.Count > 0;
}
