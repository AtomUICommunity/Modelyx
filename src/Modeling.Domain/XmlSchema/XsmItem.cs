namespace Modeling.Domain.XmlSchema;

/// <summary>
/// 表示 XML Schema 模型（XSM）中的元素、复杂类型或属性定义，支持直接生成 W3C XSD 规范文件。
/// </summary>
public sealed class XsmItem
{
    /// <summary>初始化 XML Schema 模型项实例。</summary>
    public XsmItem()
    {
    }

    /// <summary>获取或设置节点全局稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置 XML 元素或类型名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>获取或设置 XSD 节点种类。</summary>
    public XsmNodeKind Kind { get; set; } = XsmNodeKind.Element;

    /// <summary>获取或设置 XSD 数据类型（例如 <c>xs:string</c>、<c>xs:decimal</c> 或自定义复杂类型名）。</summary>
    public string DataType { get; set; } = "xs:string";

    /// <summary>获取或设置最小出现次数（默认 1）。</summary>
    public string MinOccurs { get; set; } = "1";

    /// <summary>获取或设置最大出现次数（如 <c>1</c> 或 <c>unbounded</c>）。</summary>
    public string MaxOccurs { get; set; } = "1";

    /// <summary>获取或设置父容器节点标识（顶层根节点为 <c>null</c>）。</summary>
    public string? ParentId { get; set; }

    /// <summary>获取或设置节点业务注释（导出为 <c>xs:documentation</c>）。</summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>源文件对象代码，独立于可空的 XML 声明名。</summary>
    public string? Code { get; set; }
    /// <summary>引用的声明限定名；源文件引用和匿名对象可没有 Name。</summary>
    public string? ReferenceName { get; set; }
    /// <summary>源文件 Reference 集合指向的本模型声明。</summary>
    public string? ReferenceId { get; set; }
    /// <summary>元素或属性在本模型引用的类型。</summary>
    public string? TypeId { get; set; }
    /// <summary>组中的组合方式，默认顺序。</summary>
    public string Compositor { get; set; } = "sequence";
    /// <summary>属性的 optional、required 或 prohibited 使用约束。</summary>
    public string? AttributeUse { get; set; }
    /// <summary>用声明、引用或匿名结构名显示图符和对象树。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayLabel => !string.IsNullOrWhiteSpace(Name) ? Name : !string.IsNullOrWhiteSpace(ReferenceName) ? ReferenceName :
        Kind switch { XsmNodeKind.GroupParticle => Compositor, XsmNodeKind.SimpleType => "匿名简单类型", XsmNodeKind.ComplexType => "匿名复杂类型",
            XsmNodeKind.Any => "any", XsmNodeKind.AnyAttribute => "anyAttribute", _ => Code ?? Kind.ToString() };

    /// <summary>
    /// 创建当前 XSM 节点对象的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public XsmItem Clone()
    {
        return new XsmItem
        {
            Id = Id,
            Name = Name,
            Kind = Kind,
            Code = Code, ReferenceName = ReferenceName, ReferenceId = ReferenceId, TypeId = TypeId,
            Compositor = Compositor, AttributeUse = AttributeUse,
            DataType = DataType,
            MinOccurs = MinOccurs,
            MaxOccurs = MaxOccurs,
            ParentId = ParentId,
            Comment = Comment
        };
    }
}
