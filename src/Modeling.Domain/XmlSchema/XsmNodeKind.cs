namespace Modeling.Domain.XmlSchema;

/// <summary>
/// 表示 XML Schema 模型（XSM）中节点的语义类别。
/// </summary>
public enum XsmNodeKind
{
    /// <summary>XML 元素（xs:element）。</summary>
    Element = 0,

    /// <summary>复杂类型（xs:complexType）。</summary>
    ComplexType = 1,

    /// <summary>简单类型（xs:simpleType）。</summary>
    SimpleType = 2,

    /// <summary>XML 属性（xs:attribute）。</summary>
    Attribute = 3,
    /// <summary>命名组或对它的引用。</summary>
    Group = 4,
    /// <summary>sequence、choice 或 all 组合器。</summary>
    GroupParticle = 5,
    /// <summary>属性组及其引用。</summary>
    AttributeGroup = 6,
    /// <summary>元素通配符。</summary>
    Any = 7,
    /// <summary>属性通配符。</summary>
    AnyAttribute = 8
}
