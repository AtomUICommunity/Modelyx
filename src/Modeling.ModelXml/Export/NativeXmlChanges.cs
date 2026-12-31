using System.Text;
using System.Xml;
using System.Xml.Linq;
using Modeling.ModelXml.Parsing;

namespace Modeling.ModelXml.Export;

/// <summary>把编辑前后两份投影的差异应用到原生 XML，保留投影之外的属性、对象、符号和扩展。</summary>
public sealed class NativeXmlChanges
{
    private static readonly XNamespace A = PdmXmlNamespaces.AttributeNs;
    private static readonly XNamespace O = PdmXmlNamespaces.ObjectNs;
    private readonly XDocument _original;
    private readonly Dictionary<string, string> _oldIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _newIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _usedIds;
    private Dictionary<string, XElement> _nativeById = new(StringComparer.Ordinal);
    private Dictionary<string, XElement> _beforeById = new(StringComparer.Ordinal);
    private int _nextId;

    /// <summary>读取原生 XML 并预留现有 Id，供新对象分配无冲突的引用标识。</summary>
    public NativeXmlChanges(string original)
    {
        _original = XDocument.Parse(original, LoadOptions.PreserveWhitespace);
        _usedIds = Definitions(_original).Select(e => e.Attribute("Id")!.Value).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>比较同一编辑会话生成的两份模型 XML，并以原文件的命名空间、元数据和对象为底稿写回。</summary>
    public string Apply(string before, string after) => Apply(before, after, false, false);

    /// <summary>合并原生 XML。导出器会为未指定默认图纸的 ER 模型生成首图引用，比较时排除这类临时引用。</summary>
    /// <param name="before">上一次读取或保存时的模型投影。</param>
    /// <param name="after">包含待保存编辑的模型投影。</param>
    /// <param name="wasImplicit">保存前的投影仅按图纸顺序推断默认图。</param>
    /// <param name="isImplicit">本次投影仅按图纸顺序推断默认图，例如撤销了首次指定。</param>
    /// <returns>保留未编辑内容并应用本次变更的原生 XML。</returns>
    /// <exception cref="InvalidOperationException">无法定位需修改的原始对象或编辑将使引用断开。</exception>
    public string Apply(string before, string after, bool wasImplicit, bool isImplicit)
    {
        if (before == after && wasImplicit == isImplicit) return Serialize();
        XElement oldRoot = XDocument.Parse(before).Root!;
        XElement newRoot = XDocument.Parse(after).Root!;
        XElement originalRoot = _original.Root!;
        // 用户即使选择首图，也必须把“未指定”到“显式指定”的改变写回模型根节点。
        var defaultName = PdmXmlNamespaces.CollectionNs + "DefaultDiagram";
        if (wasImplicit) oldRoot.Descendants(O + "Model").FirstOrDefault()?.Element(defaultName)?.Remove();
        if (isImplicit) newRoot.Descendants(O + "Model").FirstOrDefault()?.Element(defaultName)?.Remove();
        var oldDefinitions = Definitions(oldRoot).ToArray();
        var newDefinitions = Definitions(newRoot).ToArray();
        var nativeDefinitions = Definitions(originalRoot).ToArray();
        var nativeByObject = Index(nativeDefinitions.Where(e => ObjectId(e) != ""), e => (e.Name, ObjectId(e)));
        var newByObject = Index(newDefinitions.Where(e => ObjectId(e) != ""), e => (e.Name, ObjectId(e)));
        var newByXmlId = newDefinitions.ToDictionary(e => e.Attribute("Id")!.Value);
        var sets = new[] { oldDefinitions, newDefinitions, nativeDefinitions };
        foreach (var old in oldDefinitions)
        {
            var key = (old.Name, ObjectId(old));
            if (!nativeByObject.TryGetValue(key, out var target))
                target = Fallback(old, sets[0], sets[2], _oldIds);
            string id = target?.Attribute("Id")!.Value ?? NextId();
            _oldIds[old.Attribute("Id")!.Value] = id;
            if (!newByObject.TryGetValue(key, out var updated))
            {
                updated = Fallback(old, sets[0], sets[1], null);
                // 无 ObjectID 的连接列等在两份投影中可能完全相同。不能把它们当作新增对象。
                if (updated == null && newByXmlId.TryGetValue(old.Attribute("Id")!.Value, out var same)
                    && XNode.DeepEquals(old, same) && old.Parent?.Name == same.Parent?.Name
                    && old.Ancestors().Where(e => e.Attribute("Id") != null).Select(ObjectId)
                        .SequenceEqual(same.Ancestors().Where(e => e.Attribute("Id") != null).Select(ObjectId)))
                    updated = same;
            }
            if (updated != null) _newIds[updated.Attribute("Id")!.Value] = id;
        }
        foreach (var added in newDefinitions)
            if (!_newIds.ContainsKey(added.Attribute("Id")!.Value))
                _newIds.Add(added.Attribute("Id")!.Value, NextId());

        RewriteIds(oldRoot, _oldIds);
        RewriteIds(newRoot, _newIds);
        // 没有图纸定义的旧模型在打开时生成总图。首次指定它为默认图或修改图纸时，连同定义一起写回。
        if (oldDefinitions.FirstOrDefault(e => e.Name.LocalName is "ConceptualDiagram" or "LogicalDiagram" or "PhysicalDiagram")
                is { Parent: { } diagrams } sheet && !nativeDefinitions.Any(e => e.Name == sheet.Name) &&
            (wasImplicit && !isImplicit || !XNode.DeepEquals(diagrams, newRoot.Descendants(diagrams.Name).FirstOrDefault())))
        {
            diagrams.Parent?.Element(defaultName)?.Remove();
            diagrams.Remove();
        }
        _nativeById = Index(nativeDefinitions, e => e.Attribute("Id")!.Value);
        _beforeById = Index(oldDefinitions, e => e.Attribute("Id")!.Value);
        var originallyResolved = originalRoot.Descendants().Attributes("Ref").Where(r => _nativeById.ContainsKey(r.Value))
            .Select(r => r.Value).ToHashSet(StringComparer.Ordinal);
        Merge(originalRoot, oldRoot, newRoot);
        var remaining = Definitions(originalRoot).Select(e => e.Attribute("Id")!.Value).ToHashSet(StringComparer.Ordinal);
        // 新增的默认引用不在原文件的已解析集合中，需独立检查，避免写入悬空的 Ref。
        if (newRoot.Descendants(O + "Model").FirstOrDefault()?.Element(defaultName)?.Elements().FirstOrDefault()
                ?.Attribute("Ref") is { } preferred && !remaining.Contains(preferred.Value))
            throw new InvalidOperationException("无法定位默认图纸的原始定义，保存已停止。");
        if (originalRoot.Descendants().Attributes("Ref").Any(r => originallyResolved.Contains(r.Value) && !remaining.Contains(r.Value)))
            throw new InvalidOperationException("编辑会使文件中仍在使用的对象引用断开，保存已停止。");
        return Serialize();
    }

    /// <summary>读取 PRJ 结构底稿，用于以原工程元素为锚点更新成员及依赖。</summary>
    internal XDocument Document => _original;

    /// <summary>为新增对象发放该文件内未使用的原生 XML 标识。</summary>
    internal string NextId()
    {
        string id;
        do id = $"o{++_nextId}"; while (!_usedIds.Add(id));
        return id;
    }

    /// <summary>保留原 XML 声明、处理指令和注释，并输出与编码声明一致的 UTF-8 XML。</summary>
    internal string Serialize()
    {
        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings
               { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize }))
            _original.Save(writer);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>枚举有 XML Id 的对象定义，不将 Ref 占位算作定义。</summary>
    private static IEnumerable<XElement> Definitions(XContainer root) =>
        root.Descendants().Where(e => e.Name.Namespace == O && e.Attribute("Id") != null);

    /// <summary>规范化 的全局 ObjectID，兼容带大括号或不同大小写的 GUID。</summary>
    private static string ObjectId(XElement e)
    {
        string? id = e.Element(A + "ObjectID")?.Value;
        return string.IsNullOrWhiteSpace(id) ? "" : PdmXmlExporter.FormatObjectId(id);
    }

    /// <summary>仅索引唯一键，防止把重复定义作为某个对象的可靠定位依据。</summary>
    private static Dictionary<TKey, XElement> Index<TKey>(IEnumerable<XElement> elements, Func<XElement, TKey> key) where TKey : notnull =>
        elements.GroupBy(key).Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());

    /// <summary>没有稳定标识的用户、资源或符号使用已匹配父作用域及对象引用定位。</summary>
    private static XElement? Fallback(XElement old, XElement[] from, XElement[] to, Dictionary<string, string>? mapping)
    {
        if (old.Name.LocalName is "RootObject" or "Model")
            return to.FirstOrDefault(e => e.Name == old.Name);
        if (old.Name.LocalName == "User")
        {
            var matches = to.Where(e => e.Name == old.Name && e.Element(A + "Code")?.Value == old.Element(A + "Code")?.Value).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
        var owner = old.Ancestors().FirstOrDefault(e => e.Attribute("Id") != null);
        var ownerId = owner?.Attribute("Id")?.Value;
        var parent = mapping == null
            ? to.FirstOrDefault(e => owner != null && e.Name == owner.Name && ObjectId(owner) != "" && ObjectId(e) == ObjectId(owner))
            : to.FirstOrDefault(e => ownerId != null && mapping.GetValueOrDefault(ownerId) == e.Attribute("Id")!.Value);
        if (parent == null) return null;
        var matchesInScope = parent.Element(old.Parent!.Name)?.Elements(old.Name).Where(e => e.Attribute("Id") != null).ToArray() ?? [];
        if (mapping != null && old.Name.LocalName is "ConceptualDiagram" or "LogicalDiagram" or "PhysicalDiagram")
        {
            // 旧模型可能仅有 XML Id。只在原作用域内按唯一名称匹配，保留原始图纸及其扩展。
            var name = old.Element(A + "Name")?.Value;
            var matches = matchesInScope.Where(e => ObjectId(e) == "" && e.Element(A + "Name")?.Value == name).ToArray();
            if (matches.Length == 1) return matches[0];
        }
        if (old.Name.LocalName == "NoteSymbol")
            return mapping == null && ObjectId(old) != "" ? null :
                matchesInScope.ElementAtOrDefault(old.ElementsBeforeSelf(old.Name).Count());
        if (old.Name.LocalName == "NoteLinkSymbol" && mapping != null)
        {
            var endpoints = old.Descendants().Attributes("Ref").Select(r => mapping.GetValueOrDefault(r.Value)).ToArray();
            if (endpoints.Length != 2 || endpoints.Any(id => id == null)) return null;
            var matches = matchesInScope.Where(e => e.Descendants().Attributes("Ref").Select(r => r.Value)
                .SequenceEqual(endpoints)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
        if (old.Name.LocalName == "TargetModel" && old.Element(A + "TargetModelID") is { } targetId)
        {
            var match = matchesInScope.FirstOrDefault(e => string.Equals(e.Element(A + "TargetModelID")?.Value,
                targetId.Value, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        if (old.Name.LocalName == "DBMS") return matchesInScope.SingleOrDefault();
        if (old.Name.LocalName == "TargetModel" && old.Element(A + "TargetModelClassID") is { } classId)
            return matchesInScope.FirstOrDefault(e => e.Element(A + "TargetModelClassID")?.Value == classId.Value);
        if (old.Name.LocalName == "Identifier")
        {
            XNamespace c = PdmXmlNamespaces.CollectionNs;
            string? primary = owner?.Element(c + "PrimaryIdentifier")?.Elements().FirstOrDefault()?.Attribute("Ref")?.Value;
            if (primary == old.Attribute("Id")?.Value)
            {
                string? target = parent.Element(c + "PrimaryIdentifier")?.Elements().FirstOrDefault()?.Attribute("Ref")?.Value;
                return matchesInScope.FirstOrDefault(e => e.Attribute("Id")?.Value == target);
            }
            string? name = old.Element(A + "Name")?.Value;
            var alternatives = matchesInScope.Where(e => e.Element(A + "Name")?.Value == name).ToArray();
            return alternatives.Length == 1 ? alternatives[0] : null;
        }
        // 旧 CDM 的属性可能没有 ObjectID，按同一实体内唯一的数据项引用定位。
        if (old.Name.LocalName == "EntityAttribute" && mapping != null &&
            old.Element(PdmXmlNamespaces.CollectionNs + "DataItem")?.Elements().FirstOrDefault()?.Attribute("Ref") is { } item &&
            mapping.TryGetValue(item.Value, out var dataItemId))
        {
            var matches = matchesInScope.Where(e => e.Element(PdmXmlNamespaces.CollectionNs + "DataItem")?
                .Elements().FirstOrDefault()?.Attribute("Ref")?.Value == dataItemId).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
        if (old.Name.LocalName is "IndexColumn" or "ReferenceJoin" or "InheritanceLink")
        {
            var refs = old.Descendants().Attributes("Ref").Select(a => a.Value).Distinct().ToArray();
            var ids = refs.Select(r => mapping != null ? mapping.GetValueOrDefault(r)
                : from.FirstOrDefault(e => e.Attribute("Id")!.Value == r) is { } obj && ObjectId(obj) != ""
                    ? to.FirstOrDefault(e => e.Name == obj.Name && ObjectId(e) == ObjectId(obj))?.Attribute("Id")?.Value
                    : null).ToArray();
            if (ids.Length == 0 || ids.Any(id => id == null)) return null;
            var candidates = matchesInScope.Where(e => e.Descendants().Attributes("Ref").Select(a => a.Value)
                .Distinct().SequenceEqual(ids)).ToList();
            return candidates.Count == 1 ? candidates[0] : null;
        }
        if (!old.Name.LocalName.EndsWith("Symbol", StringComparison.Ordinal))
        {
            string? code = old.Element(A + "Code")?.Value;
            var legacy = matchesInScope.Where(e => ObjectId(e) == "" && code != null && e.Element(A + "Code")?.Value == code).ToArray();
            return legacy.Length == 1 ? legacy[0] : null;
        }
        XNamespace collections = PdmXmlNamespaces.CollectionNs;
        string? Ref(XElement e) => e.Element(collections + "Object")?.Elements().FirstOrDefault()?.Attribute("Ref")?.Value;
        var refId = Ref(old);
        if (refId == null) return null;
        var targetRef = mapping?.GetValueOrDefault(refId);
        if (mapping == null && from.FirstOrDefault(e => e.Attribute("Id")!.Value == refId) is { } def && ObjectId(def) != "")
            targetRef = to.FirstOrDefault(e => e.Name == def.Name && ObjectId(e) == ObjectId(def))?.Attribute("Id")?.Value;
        if (targetRef == null) return null;
        int ordinal = old.ElementsBeforeSelf(old.Name).Count(e => Ref(e) == refId);
        return matchesInScope.Where(e => Ref(e) == targetRef).ElementAtOrDefault(ordinal);
    }

    /// <summary>将导出时临时分配的 Id 和 Ref 映射到原文件标识，使对象编号重排不产生虚假改动。</summary>
    private static void RewriteIds(XElement root, Dictionary<string, string> mapping)
    {
        foreach (var attribute in root.DescendantsAndSelf().Attributes().Where(a => a.Name == "Id" || a.Name == "Ref"))
            if (mapping.TryGetValue(attribute.Value, out var id)) attribute.Value = id;
    }

    /// <summary>按对象标识逐层应用叶子修改，保留原文件中工作台未表示的同级元素及顺序。</summary>
    private void Merge(XElement target, XElement before, XElement after)
    {
        if (XNode.DeepEquals(before, after)) return;
        if (!before.HasElements && !after.HasElements)
        {
            target.Value = after.Value;
            return;
        }
        var oldChildren = before.Elements().ToLookup(Key);
        var newChildren = after.Elements().ToLookup(Key);
        foreach (var key in oldChildren.Select(g => g.Key).Union(newChildren.Select(g => g.Key)))
        {
            var old = oldChildren[key].ToArray();
            var updated = newChildren[key].ToArray();
            if (old.Length == updated.Length && old.Zip(updated).All(pair => XNode.DeepEquals(pair.First, pair.Second))) continue;
            var original = target.Elements(key.Name).Where(e => Key(e) == key).ToArray();
            // 空的集合分开递归处理，才能在删除最后一个已识别成员时保住原有扩展定义。
            for (int i = 0; i < Math.Max(old.Length, updated.Length); i++)
            {
                XElement? previous = old.ElementAtOrDefault(i);
                XElement? next = updated.ElementAtOrDefault(i);
                XElement? existing = original.ElementAtOrDefault(i);
                if (previous == null && next != null)
                {
                    if (existing != null && next.Name.Namespace == PdmXmlNamespaces.CollectionNs)
                        Merge(existing, new XElement(next.Name), next);
                    // 旧文件可能显式写了空默认值，投影会省略它。复用原节点，避免重开时读到第一个空值。
                    else if (existing != null && next.Name == A + "DefaultValue" && string.IsNullOrWhiteSpace(existing.Value))
                        existing.Value = next.Value;
                    else target.Add(Materialize(next));
                }
                else if (next == null && existing != null)
                {
                    if (previous!.Name.Namespace == PdmXmlNamespaces.CollectionNs)
                    {
                        Merge(existing, previous, new XElement(previous.Name));
                        if (!existing.HasElements) existing.Remove();
                    }
                    else existing.Remove();
                }
                else if (previous != null && next != null && !XNode.DeepEquals(previous, next))
                {
                    if (existing == null)
                    {
                        if (previous.Name.LocalName is "Shortcut" or "TargetModel"
                            && (target.Name.LocalName == "DBMS" || next.Element(A + "TargetModelClassID")?.Value == "4BA9F647-DAB1-11D1-9944-006097355D9B"))
                        {
                            target.Add(new XElement(next));
                            continue;
                        }
                        if (previous.Attribute("Id") != null)
                            throw new InvalidOperationException($"原文件中无法定位需要修改的 {previous.Name.LocalName}，已停止保存。");
                        existing = new XElement(next.Name);
                        target.Add(existing);
                    }
                    Merge(existing, previous, next);
                }
            }
        }
        // 保留未建模成员所在的槽位，仅对工作台确实改变顺序的同类对象或列引用重排。
        var oldKeys = before.Elements().Select(Key).ToArray();
        var newKeys = after.Elements().Select(Key).ToArray();
        foreach (var name in newKeys.Where(k => k.Id.Length > 0).Select(k => k.Name).Distinct())
        {
            var order = newKeys.Where(k => k.Name == name).ToArray();
            var oldOrder = oldKeys.Where(k => k.Name == name).ToArray();
            if (order.SequenceEqual(oldOrder) || order.Distinct().Count() != order.Length) continue;
            var orderSet = order.ToHashSet();
            var slots = target.Elements(name).Where(e => orderSet.Contains(Key(e))).ToArray();
            if (slots.Length != order.Length || slots.Select(Key).SequenceEqual(order)) continue;
            var byKey = Index(slots, Key);
            if (byKey.Count != order.Length) continue;
            var replacements = order.Select(k => new XElement(byKey[k])).ToArray();
            for (int i = 0; i < slots.Length; i++) slots[i].ReplaceWith(replacements[i]);
        }
        foreach (string name in before.Nodes().OfType<XProcessingInstruction>().Select(p => p.Target)
                     .Union(after.Nodes().OfType<XProcessingInstruction>().Select(p => p.Target)))
        {
            var previous = before.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(p => p.Target == name);
            var next = after.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(p => p.Target == name);
            if (previous?.Data == next?.Data) continue;
            target.Nodes().OfType<XProcessingInstruction>().FirstOrDefault(p => p.Target == name)?.Remove();
            if (next != null) target.Add(new XProcessingInstruction(next));
        }
    }

    /// <summary>新建定义使用投影内容。移动已有对象时，复制原生子树并合并编辑，包含未知扩展属性。</summary>
    private XElement Materialize(XElement updated)
    {
        if (updated.Attribute("Id") is { } id && _nativeById.TryGetValue(id.Value, out var source)
            && _beforeById.TryGetValue(id.Value, out var previous))
        {
            XElement copy = new(source);
            Merge(copy, previous, updated);
            return copy;
        }
        XElement created = new(updated);
        foreach (var child in created.Descendants().Where(e => e.Attribute("Id") is { } def && _nativeById.ContainsKey(def.Value))
                     .Where(e => !e.Ancestors().Any(p => p != created && p.Attribute("Id") is { } def && _nativeById.ContainsKey(def.Value))).ToArray())
            child.ReplaceWith(Materialize(child));
        return created;
    }

    /// <summary>同名字段按名称匹配，集合成员及引用按已统一的 XML 标识匹配。</summary>
    private static (XName Name, string Id) Key(XElement e) => (e.Name, e.Attribute("Id")?.Value ?? e.Attribute("Ref")?.Value ?? "");
}
