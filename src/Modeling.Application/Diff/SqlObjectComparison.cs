using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Application.Diff;

/// <summary>文件比较专用。数据库目录不包含过程等对象，不能据此判定它们被删除。</summary>
internal static class SqlObjectComparison
{
    /// <summary>把视图、过程和触发器按稳定标识或限定名对齐，触发器所属表单独映射。</summary>
    internal static void Compare(ModelDocument current, ModelDocument incoming, ModelDiffResult result)
    {
        void Match<T>(string kind, Func<ModelDocument, List<T>> list, Func<T, string> id, Func<T, string> name,
            Func<T, T> clone, params (string Key, Func<T, string?> Read, Action<T, T> Copy)[] fields) where T : class
        {
            string Key(T item) => result.Strategy == DiffMatchStrategy.ByStableId ? id(item) : name(item);
            var before = list(current).ToLookup(Key, StringComparer.OrdinalIgnoreCase);
            var after = list(incoming).ToLookup(Key, StringComparer.OrdinalIgnoreCase);
            foreach (string key in before.Select(g => g.Key).Union(after.Select(g => g.Key), StringComparer.OrdinalIgnoreCase))
            {
                if (before[key].Count() > 1 || after[key].Count() > 1)
                {
                    result.Items.Add(new() { ObjectKind = kind, Title = key, ChangeKind = DiffChangeKind.PendingConfirmation,
                        Summary = "限定名不唯一，请先消除同名冲突。", ApplyObject = _ => throw new InvalidOperationException("无法自动合并重名对象。") });
                    continue;
                }
                var old = before[key].SingleOrDefault();
                var next = after[key].SingleOrDefault();
                var prior = old == null ? null : clone(old);
                var source = next == null ? null : clone(next);
                var change = new ModelDiffItem
                {
                    ObjectKind = kind, Title = $"{kind} · {name(next ?? old!)}", ExistingObjectId = old == null ? null : id(old),
                    ChangeKind = old == null ? DiffChangeKind.Added : next == null ? DiffChangeKind.Removed : DiffChangeKind.Modified,
                    IsSelected = next != null, Summary = old == null ? "新增定义" : next == null ? "移除定义" : "选择要应用的属性"
                };
                if (prior != null && source != null)
                {
                    foreach (var field in fields.Where(f => f.Read(prior) != f.Read(source)))
                        change.PropertyChanges.Add(new(field.Key, field.Read(prior) ?? "", field.Read(source) ?? ""));
                    if (change.PropertyChanges.Count == 0) continue;
                }
                change.ApplyObject = doc =>
                {
                    var target = list(doc);
                    var local = target.SingleOrDefault(t => id(t) == change.ExistingObjectId);
                    if (prior != null && (local == null || fields.Any(f => f.Read(prior) != f.Read(local))))
                        throw new InvalidOperationException($"「{change.Title}」已改变，请重新比较。");
                    if (source == null) { target.Remove(local!); return; }
                    var merged = local == null ? clone(source) : clone(local);
                    if (local != null)
                        foreach (var field in fields.Where(f => change.PropertyChanges.Any(c => c.PropertyPath == f.Key && c.IsSelected)))
                            field.Copy(source, merged);
                    if (merged is DatabaseTrigger trigger && doc.FindTable(trigger.TableId) == null)
                        throw new InvalidOperationException("请同时合并触发器所属表。");
                    if (target.Any(t => t != local && (id(t) == id(merged) || string.Equals(name(t), name(merged), StringComparison.OrdinalIgnoreCase))))
                        throw new InvalidOperationException($"「{change.Title}」存在同名或标识冲突。");
                    if (local == null) target.Add(merged);
                    else target[target.IndexOf(local)] = merged;
                };
                result.Items.Add(change);
            }
        }

        Match<DatabaseView>("视图", d => d.Views, t => t.Id, t => t.GetQualifiedCode(), t => t.Clone(),
            ("架构", t => t.Schema, (a,b) => b.Schema = a.Schema), ("代码", t => t.Code, (a,b) => b.Code = a.Code),
            ("名称", t => t.DisplayName, (a,b) => b.DisplayName = a.DisplayName),
            ("查询", t => t.SqlQuery, (a,b) => b.SqlQuery = a.SqlQuery), ("注释", t => t.Comment, (a,b) => b.Comment = a.Comment));
        Match<StoredProcedure>("过程", d => d.StoredProcedures, t => t.Id, t => $"{t.Schema}.{t.Name}", t => t.Clone(),
            ("架构", t => t.Schema, (a,b) => b.Schema = a.Schema), ("名称", t => t.Name, (a,b) => b.Name = a.Name),
            ("参数", t => t.ParametersSignature, (a,b) => b.ParametersSignature = a.ParametersSignature),
            ("正文", t => t.BodySql, (a,b) => b.BodySql = a.BodySql),
            ("原生定义", t => t.NativeDefinition, (a,b) => b.NativeDefinition = a.NativeDefinition),
            ("注释", t => t.Comment, (a,b) => b.Comment = a.Comment));
        var normalized = incoming.Clone();
        if (result.Strategy == DiffMatchStrategy.ByQualifiedName)
            foreach (var trigger in normalized.Triggers)
            {
                var table = incoming.FindTable(trigger.TableId);
                var matches = current.Tables.Where(t => t.Schema == table?.Schema && t.Code == table.Code).ToArray();
                if (matches.Length == 1) trigger.TableId = matches[0].Id;
            }
        Match<DatabaseTrigger>("触发器", d => d == incoming ? normalized.Triggers : d.Triggers,
            t => t.Id, t => $"{t.TableId}.{t.Name}", t => t.Clone(),
            ("名称", t => t.Name, (a,b) => b.Name = a.Name), ("所属表", t => t.TableId, (a,b) => b.TableId = a.TableId),
            ("时机", t => t.Timing, (a,b) => b.Timing = a.Timing), ("事件", t => t.Event, (a,b) => b.Event = a.Event),
            ("正文", t => t.BodySql, (a,b) => b.BodySql = a.BodySql), ("注释", t => t.Comment, (a,b) => b.Comment = a.Comment));
    }
}
