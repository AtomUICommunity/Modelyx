using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Application.Diff;

/// <summary>
/// 基于稳定对象 ID 的三方模型合并引擎，实现 仓库分支三方合并与并发冲突检测。
/// </summary>
public sealed class ThreeWayMergeService : IThreeWayMergeService
{
    /// <summary>初始化三方合并服务实例。</summary>
    public ThreeWayMergeService()
    {
    }

    /// <summary>
    /// 以 <paramref name="baseDocument"/> 为共同祖先执行三方合并：
    /// 仅单侧变更的对象自动并入，两侧同时改动同一张物理表时生成精确冲突记录并按策略产出合并文档。
    /// </summary>
    /// <param name="baseDocument">共同祖先版本文档。</param>
    /// <param name="oursDocument">当前分支文档。</param>
    /// <param name="theirsDocument">远端/待并入分支文档。</param>
    /// <param name="preferTheirsOnConflict">冲突时是否优先采用 Theirs。</param>
    /// <returns>包含合并文档与冲突清单的 <see cref="ThreeWayMergeResult"/>。</returns>
    public ThreeWayMergeResult Merge(
        ModelDocument baseDocument,
        ModelDocument oursDocument,
        ModelDocument theirsDocument,
        bool preferTheirsOnConflict = false)
    {
        ArgumentNullException.ThrowIfNull(baseDocument);
        ArgumentNullException.ThrowIfNull(oursDocument);
        ArgumentNullException.ThrowIfNull(theirsDocument);

        ModelDocument merged = oursDocument.Clone();
        ThreeWayMergeResult result = new() { MergedDocument = merged };

        Dictionary<string, Table> baseTables = baseDocument.Tables.ToDictionary(t => t.Id, StringComparer.Ordinal);
        Dictionary<string, Table> oursTables = oursDocument.Tables.ToDictionary(t => t.Id, StringComparer.Ordinal);
        Dictionary<string, Table> theirsTables = theirsDocument.Tables.ToDictionary(t => t.Id, StringComparer.Ordinal);

        HashSet<string> allTableIds = [.. baseTables.Keys, .. oursTables.Keys, .. theirsTables.Keys];

        foreach (string tableId in allTableIds)
        {
            baseTables.TryGetValue(tableId, out Table? baseT);
            oursTables.TryGetValue(tableId, out Table? oursT);
            theirsTables.TryGetValue(tableId, out Table? theirsT);

            string baseSig = ComputeTableSignature(baseT);
            string oursSig = ComputeTableSignature(oursT);
            string theirsSig = ComputeTableSignature(theirsT);

            // 两侧一致，无需合并
            if (string.Equals(oursSig, theirsSig, StringComparison.Ordinal))
            {
                continue;
            }

            bool oursChanged = !string.Equals(baseSig, oursSig, StringComparison.Ordinal);
            bool theirsChanged = !string.Equals(baseSig, theirsSig, StringComparison.Ordinal);

            if (!oursChanged && theirsChanged)
            {
                // 仅 Theirs 修改或新增/删除 -> 自动无冲突合并
                ApplyTableState(merged, tableId, theirsT);
                result.AutoMergedCount++;
            }
            else if (oursChanged && !theirsChanged)
            {
                // 仅 Ours 修改 -> 保留 Ours
                result.AutoMergedCount++;
            }
            else
            {
                // 两侧均改动同一表 -> 记录并发冲突
                string title = (oursT ?? theirsT ?? baseT)?.GetQualifiedCode() ?? tableId;
                result.Conflicts.Add(new ThreeWayMergeConflict
                {
                    ObjectId = tableId,
                    ObjectTitle = $"PDM 表 {title}",
                    OursSummary = oursT is null ? "本分支已删除该表" : $"本分支：{oursT.DisplayName} ({oursT.Columns.Count} 列)",
                    TheirsSummary = theirsT is null ? "目标分支已删除该表" : $"目标分支：{theirsT.DisplayName} ({theirsT.Columns.Count} 列)",
                    Resolution = preferTheirsOnConflict ? "Theirs" : "Ours"
                });

                if (preferTheirsOnConflict)
                {
                    ApplyTableState(merged, tableId, theirsT);
                }
            }
        }

        // 合并 Theirs 新增的外键
        HashSet<string> mergedFkIds = merged.ForeignKeys.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        foreach (ForeignKey fk in theirsDocument.ForeignKeys)
        {
            if (!mergedFkIds.Contains(fk.Id)
                && merged.FindTable(fk.ParentTableId) is not null
                && merged.FindTable(fk.ChildTableId) is not null)
            {
                merged.ForeignKeys.Add(fk.Clone());
                result.AutoMergedCount++;
            }
        }

        return result;
    }

    /// <summary>
    /// 在目标文档中按最新表状态执行新增、替换或删除。
    /// </summary>
    /// <param name="targetDoc">合并目标文档。</param>
    /// <param name="tableId">表稳定标识。</param>
    /// <param name="nextState">新表状态（为空表示删除）。</param>
    private static void ApplyTableState(ModelDocument targetDoc, string tableId, Table? nextState)
    {
        int idx = targetDoc.Tables.FindIndex(t => string.Equals(t.Id, tableId, StringComparison.Ordinal));
        if (nextState is null)
        {
            if (idx >= 0)
            {
                targetDoc.Tables.RemoveAt(idx);
            }
        }
        else if (idx >= 0)
        {
            targetDoc.Tables[idx] = nextState.Clone();
        }
        else
        {
            targetDoc.Tables.Add(nextState.Clone());
        }
    }

    /// <summary>
    /// 计算物理表的确定性结构签名，用于判断某分支相对共同祖先是否发生修改。
    /// </summary>
    /// <param name="table">物理表对象。</param>
    /// <returns>结构签名文本。</returns>
    private static string ComputeTableSignature(Table? table)
    {
        if (table is null)
        {
            return "<DELETED>";
        }

        string cols = string.Join("|", table.Columns.Select(c => $"{c.Id}:{c.Code}:{c.LogicalType}:{c.Length}:{c.Precision}:{c.Scale}:{c.IsNullable}:{c.DefaultValue}"));
        string keys = string.Join("|", table.Keys.Select(k => $"{k.Name}:{k.IsPrimary}:{string.Join(",", k.ColumnIds)}"));
        return $"{table.Schema}.{table.Code}|{table.DisplayName}|{table.Comment}|{cols}|{keys}";
    }
}
