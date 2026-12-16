using System.Text;
using System.Xml.Linq;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;
using Modeling.Domain.XmlSchema;

namespace Modeling.Application.CodeGen;

/// <summary>
/// 标准 W3C XML Schema（`.xsd`）生成器，支持从 XSM 模型树直接生成 XSD，也可将 PDM 物理表映射为 XSD 复合类型。
/// </summary>
public sealed class XsdSchemaGenerator : IXsdSchemaGenerator
{
    private static readonly XNamespace Xs = "http://www.w3.org/2001/XMLSchema";

    /// <summary>
    /// 初始化 W3C XSD 生成器实例。
    /// </summary>
    public XsdSchemaGenerator()
    {
    }

    /// <summary>
    /// 生成标准 W3C XML Schema 文档文本。
    /// </summary>
    /// <param name="document">多模型文档。</param>
    /// <param name="targetNamespace">目标命名空间 URI。</param>
    /// <returns>带 XML 声明的格式化 XSD 文本。</returns>
    public string GenerateXsd(ModelDocument document, string targetNamespace = "urn:modelyx:enterprise:schema")
    {
        ArgumentNullException.ThrowIfNull(document);
        string ns = string.IsNullOrWhiteSpace(targetNamespace) ? "urn:modelyx:enterprise:schema" : targetNamespace.Trim();

        XElement schema = new(
            Xs + "schema",
            new XAttribute(XNamespace.Xmlns + "xs", Xs.NamespaceName),
            new XAttribute("targetNamespace", ns),
            new XAttribute(XNamespace.Xmlns + "tns", ns),
            new XAttribute("elementFormDefault", "qualified"));

        schema.Add(new XElement(
            Xs + "annotation",
            new XElement(Xs + "documentation", $"由 Modelyx 自动生成 - 模型：{document.DisplayName}")));

        if (document.XsmItems.Count > 0)
        {
            BuildFromXsmItems(schema, document.XsmItems);
        }
        else
        {
            BuildFromPhysicalTables(schema, document.Tables);
        }

        XDocument xDoc = new(new XDeclaration("1.0", "utf-8", null), schema);
        StringBuilder sb = new();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.Append(xDoc.Root?.ToString(SaveOptions.None));
        return sb.ToString();
    }

    /// <summary>
    /// 根据 XSM 层次结构构建 XSD 顶层元素与复合类型定义。
    /// </summary>
    /// <param name="schema">XSD 根节点。</param>
    /// <param name="items">XSM 模型节点集合。</param>
    private static void BuildFromXsmItems(XElement schema, IReadOnlyList<XsmItem> items)
    {
        List<XsmItem> roots = items.Where(i => string.IsNullOrWhiteSpace(i.ParentId)).ToList();
        foreach (XsmItem root in roots)
        {
            List<XsmItem> children = items
                .Where(c => string.Equals(c.ParentId, root.Id, StringComparison.Ordinal))
                .ToList();

            if (root.Kind == XsmNodeKind.ComplexType)
            {
                schema.Add(BuildComplexTypeElement(root, children));
            }
            else if (root.Kind == XsmNodeKind.SimpleType)
            {
                schema.Add(new XElement(
                    Xs + "simpleType",
                    new XAttribute("name", SanitizeXmlName(root.Name)),
                    new XElement(Xs + "restriction", new XAttribute("base", NormalizeXsdType(root.DataType)))));
            }
            else
            {
                XElement elem = new(Xs + "element", new XAttribute("name", SanitizeXmlName(root.Name)));
                if (children.Count == 0)
                {
                    elem.Add(new XAttribute("type", NormalizeXsdType(root.DataType)));
                }
                else
                {
                    elem.Add(BuildInlineComplexType(children));
                }

                AddDocumentationIfPresent(elem, root.Comment);
                schema.Add(elem);
            }
        }
    }

    /// <summary>
    /// 构建具名 <c>xs:complexType</c> 元素。
    /// </summary>
    /// <param name="root">复合类型节点。</param>
    /// <param name="children">下属子元素与属性节点。</param>
    /// <returns>XSD 复合类型节点。</returns>
    private static XElement BuildComplexTypeElement(XsmItem root, IReadOnlyList<XsmItem> children)
    {
        XElement complex = new(Xs + "complexType", new XAttribute("name", SanitizeXmlName(root.Name)));
        AddDocumentationIfPresent(complex, root.Comment);
        PopulateComplexContent(complex, children);
        return complex;
    }

    /// <summary>
    /// 构建内联匿名 <c>xs:complexType</c> 元素。
    /// </summary>
    /// <param name="children">子节点集合。</param>
    /// <returns>匿名复合类型元素。</returns>
    private static XElement BuildInlineComplexType(IReadOnlyList<XsmItem> children)
    {
        XElement complex = new(Xs + "complexType");
        PopulateComplexContent(complex, children);
        return complex;
    }

    /// <summary>
    /// 向复合类型中填充 <c>xs:sequence</c> 子元素与 <c>xs:attribute</c> 属性。
    /// </summary>
    /// <param name="complex">复合类型 XML 元素。</param>
    /// <param name="children">子节点列表。</param>
    private static void PopulateComplexContent(XElement complex, IReadOnlyList<XsmItem> children)
    {
        List<XsmItem> elements = children.Where(c => c.Kind != XsmNodeKind.Attribute).ToList();
        if (elements.Count > 0)
        {
            XElement sequence = new(Xs + "sequence");
            foreach (XsmItem child in elements)
            {
                XElement childElem = new(
                    Xs + "element",
                    new XAttribute("name", SanitizeXmlName(child.Name)),
                    new XAttribute("type", NormalizeXsdType(child.DataType)),
                    new XAttribute("minOccurs", string.IsNullOrWhiteSpace(child.MinOccurs) ? "0" : child.MinOccurs),
                    new XAttribute("maxOccurs", string.IsNullOrWhiteSpace(child.MaxOccurs) ? "1" : child.MaxOccurs));
                AddDocumentationIfPresent(childElem, child.Comment);
                sequence.Add(childElem);
            }

            complex.Add(sequence);
        }

        foreach (XsmItem attr in children.Where(c => c.Kind == XsmNodeKind.Attribute))
        {
            complex.Add(new XElement(
                Xs + "attribute",
                new XAttribute("name", SanitizeXmlName(attr.Name)),
                new XAttribute("type", NormalizeXsdType(attr.DataType)),
                new XAttribute("use", string.Equals(attr.MinOccurs, "1", StringComparison.Ordinal) ? "required" : "optional")));
        }
    }

    /// <summary>
    /// 当模型尚未手动定义 XSM 节点时，从 PDM 物理表自动推导标准 XSD 复合类型。
    /// </summary>
    /// <param name="schema">XSD 根节点。</param>
    /// <param name="tables">物理表集合。</param>
    private static void BuildFromPhysicalTables(XElement schema, IReadOnlyList<Table> tables)
    {
        foreach (Table table in tables)
        {
            string typeName = $"{SanitizeXmlName(table.Code)}Type";
            schema.Add(new XElement(
                Xs + "element",
                new XAttribute("name", SanitizeXmlName(table.Code)),
                new XAttribute("type", $"tns:{typeName}")));

            XElement sequence = new(Xs + "sequence");
            foreach (Column column in table.Columns)
            {
                sequence.Add(new XElement(
                    Xs + "element",
                    new XAttribute("name", SanitizeXmlName(column.Code)),
                    new XAttribute("type", MapLogicalTypeToXsd(column.LogicalType)),
                    new XAttribute("minOccurs", column.IsNullable ? "0" : "1"),
                    new XAttribute("maxOccurs", "1")));
            }

            XElement complex = new(Xs + "complexType", new XAttribute("name", typeName), sequence);
            AddDocumentationIfPresent(complex, table.Comment);
            schema.Add(complex);
        }
    }

    /// <summary>
    /// 在节点包含业务注释时附加 <c>xs:annotation/xs:documentation</c>。
    /// </summary>
    /// <param name="element">目标 XSD 元素。</param>
    /// <param name="comment">注释文本。</param>
    private static void AddDocumentationIfPresent(XElement element, string comment)
    {
        if (!string.IsNullOrWhiteSpace(comment))
        {
            element.Add(new XElement(Xs + "annotation", new XElement(Xs + "documentation", comment.Trim())));
        }
    }

    /// <summary>
    /// 将逻辑数据类型映射为标准 W3C XSD 内置类型。
    /// </summary>
    /// <param name="logicalType">逻辑数据类型。</param>
    /// <returns>XSD 类型名称。</returns>
    private static string MapLogicalTypeToXsd(LogicalDataType logicalType)
    {
        return logicalType switch
        {
            LogicalDataType.Integer => "xs:int",
            LogicalDataType.BigInteger => "xs:long",
            LogicalDataType.Decimal => "xs:decimal",
            LogicalDataType.Boolean => "xs:boolean",
            LogicalDataType.Date => "xs:date",
            LogicalDataType.DateTime => "xs:dateTime",
            LogicalDataType.Binary => "xs:base64Binary",
            _ => "xs:string"
        };
    }

    /// <summary>
    /// 规范化 XSD 类型引用，未指定前缀时自动补全 <c>xs:</c> 或 <c>tns:</c>。
    /// </summary>
    /// <param name="dataType">原始类型字符串。</param>
    /// <returns>规范的 XSD 类型引用。</returns>
    private static string NormalizeXsdType(string dataType)
    {
        if (string.IsNullOrWhiteSpace(dataType))
        {
            return "xs:string";
        }

        string trimmed = dataType.Trim();
        return trimmed.Contains(':') ? trimmed : $"tns:{SanitizeXmlName(trimmed)}";
    }

    /// <summary>
    /// 清理标识符为合法的 XML NCName 名称。
    /// </summary>
    /// <param name="raw">原始名称。</param>
    /// <returns>合法 XML 名称。</returns>
    private static string SanitizeXmlName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Item";
        }

        StringBuilder sb = new();
        foreach (char ch in raw.Trim())
        {
            if (char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.')
            {
                sb.Append(ch);
            }
            else
            {
                sb.Append('_');
            }
        }

        if (sb.Length == 0 || (!char.IsLetter(sb[0]) && sb[0] != '_'))
        {
            sb.Insert(0, '_');
        }

        return sb.ToString();
    }
}
