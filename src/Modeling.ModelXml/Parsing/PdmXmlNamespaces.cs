using System.Xml;
using System.Xml.Linq;

namespace Modeling.ModelXml.Parsing;

/// <summary>
/// 定义 XML 文档的标准命名空间 URI 及安全 XML 元素读取辅助方法。
/// 所有查询严格按命名空间 URI 识别，不依赖前缀别名（如 a/c/o）。
/// </summary>
public static class PdmXmlNamespaces
{
    /// <summary>
    /// 属性节点命名空间 URI（通常映射为前缀 <c>a</c>）。
    /// </summary>
    public static readonly XNamespace AttributeNs = "attribute";

    /// <summary>
    /// 集合容器命名空间 URI（通常映射为前缀 <c>c</c>）。
    /// </summary>
    public static readonly XNamespace CollectionNs = "collection";

    /// <summary>
    /// 实体对象命名空间 URI（通常映射为前缀 <c>o</c>）。
    /// </summary>
    public static readonly XNamespace ObjectNs = "object";

    /// <summary>
    /// 读取指定对象元素下的某个属性子元素文本内容。
    /// </summary>
    /// <param name="element">父对象 XML 元素。</param>
    /// <param name="attributeLocalName">属性本地名称（例如 <c>Name</c>、<c>Code</c>、<c>ObjectID</c>）。</param>
    /// <returns>属性文本；不存在时返回 <c>null</c>。</returns>
    public static string? GetAttributeText(XElement element, string attributeLocalName)
    {
        return element.Element(AttributeNs + attributeLocalName)?.Value?.Trim();
    }

    /// <summary>
    /// 读取指定对象元素下的集合容器元素。
    /// </summary>
    /// <param name="element">父对象 XML 元素。</param>
    /// <param name="collectionLocalName">集合本地名称（例如 <c>Tables</c>、<c>Columns</c>）。</param>
    /// <returns>匹配的集合元素；不存在时返回 <c>null</c>。</returns>
    public static XElement? GetCollection(XElement element, string collectionLocalName)
    {
        return element.Element(CollectionNs + collectionLocalName);
    }

    /// <summary>
    /// 读取集合中的对应类型引用或可通过二次索引解析的快捷方式。
    /// </summary>
    /// <param name="element">包含目标集合的对象节点。</param>
    /// <param name="collectionLocalName">集合名称，例如 <c>ParentTable</c>。</param>
    /// <param name="objectLocalName">预期的对象类型，例如 <c>Table</c>。</param>
    /// <returns>引用节点，若集合不存在或没有匹配类型则为 <c>null</c>。</returns>
    internal static XElement? GetObjectReference(XElement element, string collectionLocalName, string objectLocalName)
    {
        return GetCollection(element, collectionLocalName)?.Elements()
            .FirstOrDefault(child => child.Name == ObjectNs + objectLocalName || child.Name == ObjectNs + "Shortcut");
    }

    /// <summary>
    /// 读取引用占位的 <c>Ref</c> 或内联快捷方式的 <c>Id</c>。
    /// </summary>
    /// <param name="element">直接引用、快捷方式占位或快捷方式定义；允许为空。</param>
    /// <returns>可用于第一遍索引的 XML 标识，缺少标识时为 <c>null</c>。</returns>
    internal static string? GetReferenceId(XElement? element)
    {
        return element?.Attribute("Ref")?.Value ?? element?.Attribute("Id")?.Value;
    }

    /// <summary>
    /// 读取指定元素在源文件里的行列定位描述，供诊断报告精确定位问题节点。
    /// </summary>
    /// <param name="element">目标 XML 元素。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <returns>格式化后的位置字符串（如 <c>project.pdm:42:5</c>）。</returns>
    public static string FormatLineLocation(XElement element, string sourceName)
    {
        if (element is IXmlLineInfo lineInfo && lineInfo.HasLineInfo())
        {
            return $"{sourceName}:{lineInfo.LineNumber}:{lineInfo.LinePosition}";
        }

        return sourceName;
    }
}
