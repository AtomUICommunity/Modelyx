using Modeling.Application.Diff;

namespace Modelyx.Mcp.Tools.Results;

/// <summary>模型差异统计及当前页变更。</summary>
/// <param name="Strategy">本次比较采用的对象匹配策略。</param>
/// <param name="AddedCount">全量新增条目数。</param>
/// <param name="RemovedCount">全量删除条目数。</param>
/// <param name="ModifiedCount">全量修改条目数。</param>
/// <param name="PendingCount">需要人工确认的全量条目数。</param>
/// <param name="Changes">当前页的模型变更。</param>
internal sealed record ModelComparison(DiffMatchStrategy Strategy, int AddedCount, int RemovedCount, int ModifiedCount,
    int PendingCount, PageResult<ModelChange> Changes);
