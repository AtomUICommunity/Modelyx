namespace Modeling.Application.Diff;

/// <summary>
/// 表示三方合并（Base / Ours / Theirs）中检出的并发修改冲突条目。
/// </summary>
public sealed class ThreeWayMergeConflict
{
    /// <summary>初始化三方合并冲突条目。</summary>
    public ThreeWayMergeConflict()
    {
    }

    /// <summary>获取或设置冲突对象的稳定标识。</summary>
    public string ObjectId { get; set; } = string.Empty;

    /// <summary>获取或设置冲突对象名称与类别描述。</summary>
    public string ObjectTitle { get; set; } = string.Empty;

    /// <summary>获取或设置本分支（Ours）的变更摘要。</summary>
    public string OursSummary { get; set; } = string.Empty;

    /// <summary>获取或设置彼分支（Theirs）的变更摘要。</summary>
    public string TheirsSummary { get; set; } = string.Empty;

    /// <summary>获取或设置最终裁决策略（<c>Ours</c> 或 <c>Theirs</c>）。</summary>
    public string Resolution { get; set; } = "Ours";
}
