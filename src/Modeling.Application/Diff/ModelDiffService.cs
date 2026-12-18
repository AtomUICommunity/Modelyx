using Modeling.Application.Contracts;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Diff;

/// <summary>
/// 模型差异比较服务，支持文件版本按稳定 ID 匹配、数据库快照按方言限定名匹配以及疑似改名歧义检测。
/// </summary>
public sealed class ModelDiffService : IModelDiffService
{
    /// <summary>
    /// 初始化模型差异比较服务实例。
    /// </summary>
    public ModelDiffService()
    {
    }

    /// <summary>
    /// 将来源模型文档与当前文档按指定策略进行比较，产出新增、修改、删除与待确认四种状态的差异条目。
    /// </summary>
    /// <param name="currentDocument">当前模型文档。</param>
    /// <param name="incomingDocument">来源模型文档。</param>
    /// <param name="strategy">对象匹配策略。</param>
    /// <param name="sourceTitle">来源标题说明。</param>
    /// <returns>结构化差异结果。</returns>
    public ModelDiffResult CompareDocuments(
        ModelDocument currentDocument,
        ModelDocument incomingDocument,
        DiffMatchStrategy strategy,
        string sourceTitle)
    {
        ArgumentNullException.ThrowIfNull(currentDocument);
        ArgumentNullException.ThrowIfNull(incomingDocument);

        var result = CompareCollections(
            currentDocument.Tables,
            currentDocument.ForeignKeys,
            incomingDocument.Tables,
            incomingDocument.ForeignKeys,
            strategy,
            incomingDocument.TargetDialect,
            sourceTitle);
        SqlObjectComparison.Compare(currentDocument, incomingDocument, result);
        return result;
    }

    /// <summary>
    /// 将数据库目录快照与当前模型文档按方言限定名比较。
    /// </summary>
    /// <param name="currentDocument">当前模型文档。</param>
    /// <param name="snapshot">数据库目录快照。</param>
    /// <returns>结构化差异结果。</returns>
    public ModelDiffResult CompareWithSnapshot(ModelDocument currentDocument, DatabaseCatalogSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(currentDocument);
        ArgumentNullException.ThrowIfNull(snapshot);

        List<Table> currentTables = currentDocument.Tables;
        List<ForeignKey> currentForeignKeys = currentDocument.ForeignKeys;
        if (!string.IsNullOrEmpty(snapshot.SchemaFilter))
        {
            StringComparer comparer = snapshot.Dialect == DatabaseDialectKind.PostgreSql
                ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
            currentTables = currentTables.Where(table => comparer.Equals(table.Schema, snapshot.SchemaFilter)).ToList();
            HashSet<string> tableIds = currentTables.Select(table => table.Id).ToHashSet(StringComparer.Ordinal);
            // 筛选读取只覆盖双端都在该架构的关系，避免把未读取的跨架构关系判定为删除。
            currentForeignKeys = currentForeignKeys.Where(key =>
                tableIds.Contains(key.ChildTableId) && tableIds.Contains(key.ParentTableId)).ToList();
        }

        return CompareCollections(
            currentTables,
            currentForeignKeys,
            snapshot.Tables,
            snapshot.ForeignKeys,
            DiffMatchStrategy.ByQualifiedName,
            snapshot.Dialect,
            string.IsNullOrWhiteSpace(snapshot.SourceName) ? $"{snapshot.Dialect} 目录快照" : snapshot.SourceName);
    }

    /// <summary>
    /// 对比两组表和外键集合，并针对限定名模式下未匹配的表执行列结构相似度启发式检测以标记疑似改名。
    /// </summary>
    /// <param name="currentTables">当前表集合。</param>
    /// <param name="currentFks">当前外键集合。</param>
    /// <param name="incomingTables">来源表集合。</param>
    /// <param name="incomingFks">来源外键集合。</param>
    /// <param name="strategy">匹配策略。</param>
    /// <param name="dialect">解释来源对象限定名及名称大小写的数据库方言。</param>
    /// <param name="sourceTitle">来源名称。</param>
    /// <returns>完整差异比较结果。</returns>
    private static ModelDiffResult CompareCollections(
        List<Table> currentTables,
        List<ForeignKey> currentFks,
        List<Table> incomingTables,
        List<ForeignKey> incomingFks,
        DiffMatchStrategy strategy,
        DatabaseDialectKind dialect,
        string sourceTitle)
    {
        ModelDiffResult result = new()
        {
            Strategy = strategy,
            SourceTitle = sourceTitle
        };

        List<Table> unmatchedCurrent = [];
        List<Table> unmatchedIncoming = [];
        DiffReferenceMap referenceMap = new();
        StringComparer identifierComparer = dialect == DatabaseDialectKind.PostgreSql
            ? StringComparer.Ordinal
            : StringComparer.OrdinalIgnoreCase;

        Dictionary<string, Table> currentLookup = strategy == DiffMatchStrategy.ByStableId
            ? currentTables.ToDictionary(table => table.Id, StringComparer.Ordinal)
            : currentTables.ToDictionary(table => NormalizeQualifiedKey(table, dialect), identifierComparer);

        HashSet<string> matchedCurrentIds = new(StringComparer.Ordinal);

        foreach (Table incoming in incomingTables)
        {
            string lookupKey = strategy == DiffMatchStrategy.ByStableId
                ? incoming.Id
                : NormalizeQualifiedKey(incoming, dialect);

            if (currentLookup.TryGetValue(lookupKey, out Table? existing))
            {
                matchedCurrentIds.Add(existing.Id);
                // 目录快照每次生成自己的对象标识，先还原到目标标识再比较约束和外键。
                Table mappedIncoming = strategy == DiffMatchStrategy.ByQualifiedName
                    ? referenceMap.RebaseTable(existing, incoming, identifierComparer)
                    : incoming.Clone();
                string? diffSummary = DescribeTableDifference(existing, mappedIncoming, out List<DiffPropertyChange> tablePropChanges);
                if (diffSummary is not null)
                {
                    result.Items.Add(new ModelDiffItem
                    {
                        ChangeKind = DiffChangeKind.Modified,
                        ObjectKind = "Table",
                        Title = incoming.GetQualifiedCode(),
                        Summary = diffSummary,
                        IsSelected = true,
                        ExistingObjectId = existing.Id,
                        IncomingTable = mappedIncoming,
                        PropertyChanges = tablePropChanges
                    });
                }
            }
            else
            {
                unmatchedIncoming.Add(incoming);
            }
        }

        foreach (Table existing in currentTables)
        {
            if (!matchedCurrentIds.Contains(existing.Id))
            {
                unmatchedCurrent.Add(existing);
            }
        }

        // 在按方言限定名匹配时，若未匹配的来源表与旧表拥有较高列重合度，标记为“待确认（疑似重命名）”
        HashSet<string> pairedRemovedIds = new(StringComparer.Ordinal);
        foreach (Table incoming in unmatchedIncoming)
        {
            Table? renameCandidate = strategy == DiffMatchStrategy.ByQualifiedName
                ? FindBestRenameCandidate(incoming, unmatchedCurrent, pairedRemovedIds, identifierComparer)
                : null;

            if (renameCandidate is not null)
            {
                pairedRemovedIds.Add(renameCandidate.Id);
                result.Items.Add(new ModelDiffItem
                {
                    ChangeKind = DiffChangeKind.PendingConfirmation,
                    ObjectKind = "Table",
                    Title = $"{renameCandidate.GetQualifiedCode()} → {incoming.GetQualifiedCode()}",
                    Summary = $"列结构高度相似，疑似由“{renameCandidate.GetQualifiedCode()}”重命名为“{incoming.GetQualifiedCode()}”。",
                    AmbiguityHint = "勾选并应用将按重命名更新现有表，从而保留已有稳定 ID 与图纸符号绑定。",
                    IsSelected = false,
                    ExistingObjectId = renameCandidate.Id,
                    IncomingTable = referenceMap.RebaseTable(renameCandidate, incoming, identifierComparer)
                });
            }
            else
            {
                result.Items.Add(new ModelDiffItem
                {
                    ChangeKind = DiffChangeKind.Added,
                    ObjectKind = "Table",
                    Title = incoming.GetQualifiedCode(),
                    Summary = $"新增表（包含 {incoming.Columns.Count} 列、{incoming.Keys.Count} 个键约束、{incoming.Indexes.Count} 个索引）。",
                    IsSelected = true,
                    IncomingTable = incoming.Clone()
                });
            }
        }

        foreach (Table removed in unmatchedCurrent)
        {
            if (pairedRemovedIds.Contains(removed.Id))
            {
                continue;
            }

            result.Items.Add(new ModelDiffItem
            {
                ChangeKind = DiffChangeKind.Removed,
                ObjectKind = "Table",
                Title = removed.GetQualifiedCode(),
                Summary = $"来源模型中不存在该表（当前含 {removed.Columns.Count} 列）。",
                IsSelected = false,
                ExistingObjectId = removed.Id
            });
        }

        CompareForeignKeys(currentFks, incomingFks, strategy, identifierComparer, referenceMap, result);
        return result;
    }

    /// <summary>
    /// 对比外键集合并将新增、修改与删除的外键差异加入结果列表。
    /// </summary>
    /// <param name="currentFks">当前外键集合。</param>
    /// <param name="incomingFks">来源外键集合。</param>
    /// <param name="strategy">匹配策略。</param>
    /// <param name="identifierComparer">匹配外键约束名称时采用的方言比较器。</param>
    /// <param name="referenceMap">将来源外键定位到目标模型稳定表、列和键的映射。</param>
    /// <param name="result">差异结果容器。</param>
    private static void CompareForeignKeys(
        List<ForeignKey> currentFks,
        List<ForeignKey> incomingFks,
        DiffMatchStrategy strategy,
        StringComparer identifierComparer,
        DiffReferenceMap referenceMap,
        ModelDiffResult result)
    {
        // 源文件 PDM 也允许同一子表包含多个同名引用；保留分组以便根据来源标识或引用目标进一步匹配。
        ILookup<string, ForeignKey> currentLookup = strategy == DiffMatchStrategy.ByStableId
            ? currentFks.ToLookup(fk => fk.Id, StringComparer.Ordinal)
            : currentFks.ToLookup(fk => $"{fk.ChildTableId}\0{fk.ConstraintName}", identifierComparer);

        HashSet<string> matchedIds = new(StringComparer.Ordinal);

        foreach (ForeignKey source in incomingFks)
        {
            ForeignKey incoming = referenceMap.RebaseForeignKey(source);
            string key = strategy == DiffMatchStrategy.ByStableId
                ? incoming.Id
                : $"{incoming.ChildTableId}\0{incoming.ConstraintName}";
            ForeignKey? existing = MatchForeignKey(currentLookup[key].Where(candidate => !matchedIds.Contains(candidate.Id)), incoming);
            if (existing is not null)
            {
                matchedIds.Add(existing.Id);
                string? summary = DescribeForeignKeyDifference(existing, incoming, out List<DiffPropertyChange> fkPropChanges);
                if (summary is not null)
                {
                    result.Items.Add(new ModelDiffItem
                    {
                        ChangeKind = DiffChangeKind.Modified,
                        ObjectKind = "ForeignKey",
                        Title = incoming.ConstraintName,
                        Summary = summary,
                        IsSelected = true,
                        ExistingObjectId = existing.Id,
                        IncomingForeignKey = incoming,
                        PropertyChanges = fkPropChanges
                    });
                }
            }
            else
            {
                result.Items.Add(new ModelDiffItem
                {
                    ChangeKind = DiffChangeKind.Added,
                    ObjectKind = "ForeignKey",
                    Title = incoming.ConstraintName,
                    Summary = $"新增外键约束（{incoming.ColumnPairs.Count} 组列配对，ON DELETE {incoming.DeleteAction}）。",
                    IsSelected = true,
                    IncomingForeignKey = incoming
                });
            }
        }

        foreach (ForeignKey existing in currentFks)
        {
            if (!matchedIds.Contains(existing.Id))
            {
                result.Items.Add(new ModelDiffItem
                {
                    ChangeKind = DiffChangeKind.Removed,
                    ObjectKind = "ForeignKey",
                    Title = existing.ConstraintName,
                    Summary = "来源模型中已移除该外键约束。",
                    IsSelected = false,
                    ExistingObjectId = existing.Id
                });
            }
        }
    }

    /// <summary>
    /// 在同名候选组内定位唯一来源引用，优先使用来源标识，其次使用引用的父表、目标键和有序列配对。
    /// </summary>
    /// <param name="candidates">尚未匹配且名称及子表一致的外键候选。</param>
    /// <param name="incoming">父子表、键和列 ID 已转换至当前模型的来源外键。</param>
    /// <returns>唯一匹配的外键；无法消歧时为 <c>null</c>。</returns>
    private static ForeignKey? MatchForeignKey(IEnumerable<ForeignKey> candidates, ForeignKey incoming)
    {
        ForeignKey[] group = candidates.ToArray();
        if (group.Length <= 1)
        {
            return group.FirstOrDefault();
        }

        ForeignKey[] sameSource = group.Where(candidate => candidate.Id == incoming.Id
            || (incoming.SourceObjectId is not null && candidate.SourceObjectId == incoming.SourceObjectId)).ToArray();
        if (sameSource.Length == 1)
        {
            return sameSource[0];
        }

        ForeignKey[] sameParent = group.Where(candidate => candidate.ParentTableId == incoming.ParentTableId).ToArray();
        if (sameParent.Length <= 1)
        {
            return sameParent.FirstOrDefault();
        }

        ForeignKey[] sameMapping = sameParent.Where(candidate => candidate.TargetKeyId == incoming.TargetKeyId
            && candidate.ColumnPairs.Select(pair => (pair.ParentColumnId, pair.ChildColumnId))
                .SequenceEqual(incoming.ColumnPairs.Select(pair => (pair.ParentColumnId, pair.ChildColumnId)))).ToArray();
        return sameMapping.Length == 1 ? sameMapping[0] : null;
    }

    /// <summary>
    /// 比较外键两端、目标键、按顺序的父子列映射、引用操作及说明字段，并收集属性级变更明细。
    /// </summary>
    /// <param name="existing">目标模型的外键定义。</param>
    /// <param name="incoming">已统一引用标识的来源外键定义。</param>
    /// <param name="propertyChanges">输出的属性级细粒度变更列表。</param>
    /// <returns>发生变化的属性摘要；全部一致时为 <c>null</c>。</returns>
    private static string? DescribeForeignKeyDifference(ForeignKey existing, ForeignKey incoming, out List<DiffPropertyChange> propertyChanges)
    {
        List<string> changes = [];
        propertyChanges = [];
        if (existing.ParentTableId != incoming.ParentTableId || existing.ChildTableId != incoming.ChildTableId
            || existing.TargetKeyId != incoming.TargetKeyId || existing.TargetIndexId != incoming.TargetIndexId)
        {
            changes.Add("引用表或目标键变更");
            propertyChanges.Add(new DiffPropertyChange("ForeignKey.Target", $"{existing.ParentTableId}/{existing.TargetKeyId}", $"{incoming.ParentTableId}/{incoming.TargetKeyId}"));
        }

        if (!existing.ColumnPairs.Select(pair => (pair.ParentColumnId, pair.ChildColumnId))
                .SequenceEqual(incoming.ColumnPairs.Select(pair => (pair.ParentColumnId, pair.ChildColumnId))))
        {
            changes.Add("父子列配对或顺序变更");
            propertyChanges.Add(new DiffPropertyChange("ForeignKey.ColumnPairs", $"{existing.ColumnPairs.Count} 组", $"{incoming.ColumnPairs.Count} 组"));
        }

        if (existing.UpdateAction != incoming.UpdateAction)
        {
            changes.Add($"更新规则 {existing.UpdateAction} → {incoming.UpdateAction}");
            propertyChanges.Add(new DiffPropertyChange("ForeignKey.UpdateAction", existing.UpdateAction.ToString(), incoming.UpdateAction.ToString()));
        }

        if (existing.DeleteAction != incoming.DeleteAction)
        {
            changes.Add($"删除规则 {existing.DeleteAction} → {incoming.DeleteAction}");
            propertyChanges.Add(new DiffPropertyChange("ForeignKey.DeleteAction", existing.DeleteAction.ToString(), incoming.DeleteAction.ToString()));
        }

        if (existing.ConstraintName != incoming.ConstraintName || existing.DisplayName != incoming.DisplayName
            || existing.Comment != incoming.Comment || existing.SourceObjectId != incoming.SourceObjectId)
        {
            changes.Add("约束名称、说明或来源变更");
            if (existing.ConstraintName != incoming.ConstraintName)
            {
                propertyChanges.Add(new DiffPropertyChange("ForeignKey.ConstraintName", existing.ConstraintName, incoming.ConstraintName));
            }

            if (existing.Comment != incoming.Comment)
            {
                propertyChanges.Add(new DiffPropertyChange("ForeignKey.Comment", existing.Comment, incoming.Comment));
            }
        }

        return changes.Count == 0 ? null : string.Join("；", changes);
    }

    /// <summary>
    /// 比较两张表的列、键、索引和基础属性，若存在差异则返回中文摘要与属性级变更明细，否则返回 <c>null</c>。
    /// </summary>
    /// <param name="existing">当前文档中的表。</param>
    /// <param name="incoming">来源模型中的表。</param>
    /// <param name="propertyChanges">输出的属性级细粒度变更列表。</param>
    /// <returns>差异描述文本；完全一致时返回 <c>null</c>。</returns>
    private static string? DescribeTableDifference(Table existing, Table incoming, out List<DiffPropertyChange> propertyChanges)
    {
        List<string> changes = [];
        propertyChanges = [];

        if (!string.Equals(existing.Code, incoming.Code, StringComparison.Ordinal))
        {
            changes.Add($"表标识符 {existing.Code} → {incoming.Code}");
            propertyChanges.Add(new DiffPropertyChange("Table.Code", existing.Code, incoming.Code));
        }

        if (!string.Equals(existing.Schema, incoming.Schema, StringComparison.Ordinal))
        {
            changes.Add($"架构 {existing.Schema} → {incoming.Schema}");
            propertyChanges.Add(new DiffPropertyChange("Table.Schema", existing.Schema, incoming.Schema));
        }

        if (!string.Equals(existing.DisplayName, incoming.DisplayName, StringComparison.Ordinal))
        {
            changes.Add($"显示名 {existing.DisplayName} → {incoming.DisplayName}");
            propertyChanges.Add(new DiffPropertyChange("Table.DisplayName", existing.DisplayName, incoming.DisplayName));
        }

        if (existing.Comment != incoming.Comment || existing.SourceObjectId != incoming.SourceObjectId)
        {
            changes.Add("表注释或来源变更");
            if (existing.Comment != incoming.Comment)
            {
                propertyChanges.Add(new DiffPropertyChange("Table.Comment", existing.Comment, incoming.Comment));
            }
        }

        if (existing.Columns.Count != incoming.Columns.Count)
        {
            changes.Add($"列数 {existing.Columns.Count} → {incoming.Columns.Count}");
            propertyChanges.Add(new DiffPropertyChange("Table.Columns.Count", existing.Columns.Count.ToString(), incoming.Columns.Count.ToString()));
        }
        else
        {
            for (int i = 0; i < existing.Columns.Count; i++)
            {
                Column a = existing.Columns[i];
                Column b = incoming.Columns[i];
                if (a.Id != b.Id || a.Code != b.Code || a.DisplayName != b.DisplayName
                    || a.LogicalType != b.LogicalType
                    || a.DialectTypeOverride != b.DialectTypeOverride || a.DomainId != b.DomainId
                    || a.Length != b.Length
                    || a.ConceptualType != b.ConceptualType || a.PreferNumeric != b.PreferNumeric
                    || a.Precision != b.Precision
                    || a.Scale != b.Scale
                    || a.IsNullable != b.IsNullable
                    || a.IsIdentity != b.IsIdentity || a.DefaultValue != b.DefaultValue
                    || a.Comment != b.Comment || a.SourceObjectId != b.SourceObjectId)
                {
                    changes.Add($"列“{b.Code}”定义变更");
                    if (a.LogicalType != b.LogicalType)
                        propertyChanges.Add(new DiffPropertyChange($"Column[{b.Code}].LogicalType", a.LogicalType.ToString(), b.LogicalType.ToString()));
                    if (a.Length != b.Length)
                        propertyChanges.Add(new DiffPropertyChange($"Column[{b.Code}].Length", a.Length?.ToString() ?? "默认", b.Length?.ToString() ?? "默认"));
                    if (a.IsNullable != b.IsNullable)
                        propertyChanges.Add(new DiffPropertyChange($"Column[{b.Code}].IsNullable", a.IsNullable.ToString(), b.IsNullable.ToString()));
                    if (a.DefaultValue != b.DefaultValue)
                        propertyChanges.Add(new DiffPropertyChange($"Column[{b.Code}].DefaultValue", a.DefaultValue ?? "", b.DefaultValue ?? ""));
                    if (a.Comment != b.Comment)
                        propertyChanges.Add(new DiffPropertyChange($"Column[{b.Code}].Comment", a.Comment, b.Comment));
                }
            }
        }

        if (existing.Keys.Count != incoming.Keys.Count)
        {
            changes.Add($"键约束数 {existing.Keys.Count} → {incoming.Keys.Count}");
            propertyChanges.Add(new DiffPropertyChange("Table.Keys.Count", existing.Keys.Count.ToString(), incoming.Keys.Count.ToString()));
        }
        else if (incoming.Keys.Any(key => !existing.Keys.Any(original =>
                     original.Id == key.Id && original.Name == key.Name && original.IsPrimary == key.IsPrimary
                     && original.SourceObjectId == key.SourceObjectId && original.ColumnIds.SequenceEqual(key.ColumnIds))))
        {
            changes.Add("键约束定义或列顺序变更");
            propertyChanges.Add(new DiffPropertyChange("Table.Keys", "原键集合", "新键集合"));
        }

        if (existing.Indexes.Count != incoming.Indexes.Count)
        {
            changes.Add($"索引数 {existing.Indexes.Count} → {incoming.Indexes.Count}");
            propertyChanges.Add(new DiffPropertyChange("Table.Indexes.Count", existing.Indexes.Count.ToString(), incoming.Indexes.Count.ToString()));
        }
        else if (incoming.Indexes.Any(index => !existing.Indexes.Any(original =>
                     original.Id == index.Id && original.Name == index.Name && original.IsUnique == index.IsUnique
                     && original.Comment == index.Comment
                     && original.Columns.Select(column => (column.ColumnId, column.Direction))
                         .SequenceEqual(index.Columns.Select(column => (column.ColumnId, column.Direction))))))
        {
            changes.Add("索引定义、列顺序或排序方向变更");
            propertyChanges.Add(new DiffPropertyChange("Table.Indexes", "原索引集合", "新索引集合"));
        }

        return changes.Count == 0 ? null : string.Join("；", changes);
    }

    /// <summary>
    /// 在未匹配的旧表集合中查找列集合相似度达到阈值（>= 60%）的最佳重命名候选表。
    /// </summary>
    /// <param name="incoming">未匹配的来源表。</param>
    /// <param name="unmatchedCurrent">未匹配的当前表集合。</param>
    /// <param name="alreadyPairedIds">已被其他候选占用的表标识集合。</param>
    /// <param name="identifierComparer">计算列标识符重叠度时采用的方言比较器。</param>
    /// <returns>相似度最高的候选表；无合适候选时返回 <c>null</c>。</returns>
    private static Table? FindBestRenameCandidate(
        Table incoming,
        List<Table> unmatchedCurrent,
        HashSet<string> alreadyPairedIds,
        StringComparer identifierComparer)
    {
        HashSet<string> incomingCols = incoming.Columns
            .Select(col => col.Code)
            .ToHashSet(identifierComparer);

        if (incomingCols.Count == 0)
        {
            return null;
        }

        Table? bestCandidate = null;
        double bestScore = 0.0;

        foreach (Table candidate in unmatchedCurrent)
        {
            if (alreadyPairedIds.Contains(candidate.Id) || candidate.Columns.Count == 0)
            {
                continue;
            }

            HashSet<string> candidateCols = candidate.Columns
                .Select(col => col.Code)
                .ToHashSet(identifierComparer);

            int intersectCount = incomingCols.Intersect(candidateCols, identifierComparer).Count();
            int unionCount = incomingCols.Union(candidateCols, identifierComparer).Count();
            double jaccard = unionCount == 0 ? 0.0 : (double)intersectCount / unionCount;

            if (jaccard >= 0.6 && jaccard > bestScore)
            {
                bestScore = jaccard;
                bestCandidate = candidate;
            }
        }

        return bestCandidate;
    }

    /// <summary>
    /// 计算用于限定名匹配的规范化表键字符串。
    /// </summary>
    /// <param name="table">物理表对象。</param>
    /// <param name="dialect">在架构缺省时确定默认架构的数据库方言。</param>
    /// <returns>规范化的架构限定名键。</returns>
    private static string NormalizeQualifiedKey(Table table, DatabaseDialectKind dialect)
    {
        string schema = string.IsNullOrWhiteSpace(table.Schema)
            ? dialect switch { DatabaseDialectKind.SqlServer => "dbo", DatabaseDialectKind.PostgreSql => "public", _ => string.Empty }
            : table.Schema;
        return $"{schema}\0{table.Code}";
    }
}
