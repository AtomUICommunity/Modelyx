using System.Xml.Linq;

namespace Modeling.ModelXml.Parsing;

/// <summary>
/// 解析源文件用来连接同一 PDM 文件内跨包对象的快捷方式，保留外部目标的定位信息。
/// </summary>
internal sealed class PdmShortcutResolver
{
    private readonly Dictionary<string, (string XmlId, XName Kind)> _targets = new(StringComparer.Ordinal);
    private readonly List<XElement> _unresolved = [];

    /// <summary>
    /// 从文档中按原始对象标识绑定内部快捷方式，过滤显式指向其他文件的引用。
    /// </summary>
    /// <param name="modelElement">包含所有内嵌定义、快捷方式和 TargetModel 记录的主模型。</param>
    public PdmShortcutResolver(XElement modelElement)
    {
        XNamespace objectNs = PdmXmlNamespaces.ObjectNs;
        var identities = modelElement.Descendants()
            .Where(element => element.Name.Namespace == objectNs && element.Attribute("Id") is not null)
            .Select(element => (ObjectId: PdmXmlNamespaces.GetAttributeText(element, "ObjectID"), Definition: element))
            .Where(item => !string.IsNullOrEmpty(item.ObjectId))
            .ToLookup(item => item.ObjectId!, item => item.Definition, StringComparer.OrdinalIgnoreCase);

        // file:///. 是源文件在 TargetModel 中为当前文件写入的地址；其他显式地址不因 GUID 偶然相同而绑定。
        HashSet<string> externalShortcuts = modelElement.Descendants(objectNs + "TargetModel")
            .Where(element => IsExternalTarget(PdmXmlNamespaces.GetAttributeText(element, "TargetModelURL")))
            .SelectMany(element => PdmXmlNamespaces.GetCollection(element, "SessionShortcuts")?.Elements(objectNs + "Shortcut") ?? [])
            .Select(PdmXmlNamespaces.GetReferenceId)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        foreach (XElement shortcut in modelElement.Descendants(objectNs + "Shortcut"))
        {
            if (shortcut.Attribute("Id")?.Value is not string id || shortcut.Parent?.Name == PdmXmlNamespaces.CollectionNs + "DBMS")
            {
                continue;
            }

            string? targetId = PdmXmlNamespaces.GetAttributeText(shortcut, "TargetID");
            if (!externalShortcuts.Contains(id) && !IsExternalTarget(PdmXmlNamespaces.GetAttributeText(shortcut, "TargetModelURL"))
                && !string.IsNullOrEmpty(targetId))
            {
                XElement[] matches = identities[targetId].Take(2).ToArray();
                if (matches.Length == 1 && matches[0].Attribute("Id")?.Value is string xmlId
                    && matches[0].Name != objectNs + "Shortcut")
                {
                    _targets.TryAdd(id, (xmlId, matches[0].Name));
                    continue;
                }
            }

            _unresolved.Add(shortcut);
        }
    }

    /// <summary>
    /// 无法在当前文件安全绑定的快捷方式定义，包含显式外部地址、缺失目标或重复标识。
    /// </summary>
    public IReadOnlyList<XElement> Unresolved => _unresolved;

    /// <summary>
    /// 将已解析快捷方式加入同类型的第一遍对象索引，使类型不同的目标不会误绑定。
    /// </summary>
    /// <typeparam name="T">索引对应的领域对象类型。</typeparam>
    /// <param name="index">由源 XML 实体定义 ID 索引的领域对象表。</param>
    /// <param name="localName">该对象类型在 的本地 XML 名称。</param>
    public void AddAliases<T>(Dictionary<string, T> index, string localName)
    {
        XName kind = PdmXmlNamespaces.ObjectNs + localName;
        foreach (var (alias, target) in _targets)
        {
            if (target.Kind == kind && index.TryGetValue(target.XmlId, out T? item))
            {
                index.TryAdd(alias, item);
            }
        }
    }

    /// <summary>
    /// 判断地址是否显式指向当前模型以外的目标文件。
    /// </summary>
    /// <param name="location">TargetModel 或 Shortcut 提供的目标路径。</param>
    /// <returns>含具体外部文件地址时返回 <c>true</c>。</returns>
    private static bool IsExternalTarget(string? location)
    {
        return !string.IsNullOrWhiteSpace(location) && location != "file:///." && location != ".";
    }
}
