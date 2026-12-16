using Modeling.Domain.Documents;

namespace Modeling.Application.Diff;

/// <summary>
/// 定义模型三方合并（3-Way Merge）服务契约，基于共同祖先（Base）对比当前分支（Ours）与目标分支（Theirs），自动合并无冲突修改并精确列出并发冲突。
/// </summary>
public interface IThreeWayMergeService
{
    /// <summary>
    /// 执行三方合并。
    /// </summary>
    /// <param name="baseDocument">共同祖先版本文档。</param>
    /// <param name="oursDocument">当前活动分支文档。</param>
    /// <param name="theirsDocument">待并入分支文档。</param>
    /// <param name="preferTheirsOnConflict">发生并发冲突时默认优先采用 Theirs 还是 Ours。</param>
    /// <returns>三方合并结果（含合并后文档与冲突列表）。</returns>
    ThreeWayMergeResult Merge(
        ModelDocument baseDocument,
        ModelDocument oursDocument,
        ModelDocument theirsDocument,
        bool preferTheirsOnConflict = false);
}
