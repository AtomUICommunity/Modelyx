using Modeling.Domain.Physical;

namespace Modeling.Application.Diff;

/// <summary>
/// 将来源表、列和键的标识映射到目标模型，使快照比较及合并使用同一组稳定引用。
/// </summary>
internal sealed class DiffReferenceMap
{
    private readonly Dictionary<string, string> _tableIds = new(StringComparer.Ordinal);
    private readonly Dictionary<(string TableId, string ObjectId), string> _columnIds = [];
    private readonly Dictionary<(string TableId, string ObjectId), string> _keyIds = [];

    /// <summary>
    /// 复制来源表，并按已匹配目标的 ID 更新表、列、键和索引内部引用。
    /// </summary>
    /// <param name="existing">已按限定名匹配或经预览标记为疑似改名的目标表。</param>
    /// <param name="incoming">带独立局部 ID 的来源表，保持原样。</param>
    /// <param name="identifierComparer">用于匹配数据库标识符的方言比较器。</param>
    /// <returns>可按目标文档标识应用的来源表副本。</returns>
    public Table RebaseTable(Table existing, Table incoming, StringComparer identifierComparer)
    {
        Table rebased = incoming.Clone();
        _tableIds[incoming.Id] = existing.Id;
        rebased.Id = existing.Id;
        foreach (Column column in rebased.Columns)
        {
            Column? match = existing.FindColumn(column.Id)
                ?? FindUniqueMatch(existing.Columns, value => value.Code, column.Code, identifierComparer);
            if (match is not null)
            {
                _columnIds[(incoming.Id, column.Id)] = match.Id;
                column.Id = match.Id;
            }
        }

        foreach (TableKey key in rebased.Keys)
        {
            TableKey? match = existing.Keys.Find(value => value.Id == key.Id)
                ?? FindUniqueMatch(existing.Keys, value => value.Name, key.Name, identifierComparer);
            if (match is not null)
            {
                _keyIds[(incoming.Id, key.Id)] = match.Id;
                key.Id = match.Id;
            }

            key.ColumnIds = key.ColumnIds.Select(id => _columnIds.GetValueOrDefault((incoming.Id, id), id)).ToList();
        }

        foreach (TableIndex index in rebased.Indexes)
        {
            TableIndex? match = existing.Indexes.Find(value => value.Id == index.Id)
                ?? FindUniqueMatch(existing.Indexes, value => value.Name, index.Name, identifierComparer);
            if (match is not null)
            {
                index.Id = match.Id;
            }

            foreach (IndexColumn column in index.Columns)
            {
                column.ColumnId = _columnIds.GetValueOrDefault((incoming.Id, column.ColumnId), column.ColumnId);
            }
        }

        return rebased;
    }

    /// <summary>
    /// 将来源外键两端与列配对定位到目标模型；未匹配的新增对象保留来源 ID。
    /// </summary>
    /// <param name="incoming">快照或比较文件中的来源外键，保持原样。</param>
    /// <returns>与目标模型对象标识统一后的外键副本。</returns>
    public ForeignKey RebaseForeignKey(ForeignKey incoming)
    {
        ForeignKey rebased = incoming.Clone();
        rebased.ParentTableId = _tableIds.GetValueOrDefault(incoming.ParentTableId, incoming.ParentTableId);
        rebased.ChildTableId = _tableIds.GetValueOrDefault(incoming.ChildTableId, incoming.ChildTableId);
        rebased.TargetKeyId = _keyIds.GetValueOrDefault((incoming.ParentTableId, incoming.TargetKeyId), incoming.TargetKeyId);
        foreach (ForeignKeyColumnPair pair in rebased.ColumnPairs)
        {
            pair.ParentColumnId = _columnIds.GetValueOrDefault((incoming.ParentTableId, pair.ParentColumnId), pair.ParentColumnId);
            pair.ChildColumnId = _columnIds.GetValueOrDefault((incoming.ChildTableId, pair.ChildColumnId), pair.ChildColumnId);
        }

        return rebased;
    }

    /// <summary>
    /// 按数据库标识符查找唯一匹配项，避免将多个同名对象合并到任意一个对象。
    /// </summary>
    /// <typeparam name="T">提供物理标识符的列、键或索引类型。</typeparam>
    /// <param name="items">当前表内可匹配的同类对象。</param>
    /// <param name="nameSelector">读取列编码或约束名称的委托。</param>
    /// <param name="name">来源对象的数据库标识符。</param>
    /// <param name="comparer">方言采用的标识符比较器。</param>
    /// <returns>唯一匹配的对象；零项或多项匹配时为 <c>null</c>。</returns>
    private static T? FindUniqueMatch<T>(IEnumerable<T> items, Func<T, string> nameSelector, string name, StringComparer comparer)
        where T : class
    {
        T[] matches = items.Where(item => comparer.Equals(nameSelector(item), name)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
}
