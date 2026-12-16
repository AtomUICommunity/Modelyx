namespace Modeling.Domain.ObjectOriented;

/// <summary>
/// 表示面向对象模型（OOM / UML 类图）中的类、接口、抽象类或枚举定义，支持多语言代码生成与源表溯源。
/// </summary>
public sealed class OomClassifier
{
    /// <summary>
    /// 初始化 UML 分类器实例。
    /// </summary>
    public OomClassifier()
    {
    }

    /// <summary>
    /// 获取或设置分类器的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置所属包或命名空间名称（如 <c>Enterprise.Domain.Orders</c>）。
    /// </summary>
    public string Namespace { get; set; } = "Enterprise.Domain";

    /// <summary>
    /// 获取或设置中文业务显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置类型代码标识符（如 <c>Order</c>、<c>IOrderRepository</c>）。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置分类器类型（类、接口、抽象类或枚举）。
    /// </summary>
    public OomClassifierKind Kind { get; set; } = OomClassifierKind.Class;

    /// <summary>源文件对象所属模型包，与编程语言命名空间独立。</summary>
    public string? PackageId { get; set; }

    /// <summary>源文件对象存在编号时保留其文字，包括前导零。</summary>
    public string? NumberId { get; set; }

    /// <summary>用例先决条件，保留源文件富文本。</summary>
    public string? PreCondition { get; set; }

    /// <summary>用例完成条件，保留源文件富文本。</summary>
    public string? PostCondition { get; set; }

    /// <summary>
    /// 获取或设置属性/字段或枚举值集合。
    /// </summary>
    public List<OomAttribute> Attributes { get; set; } = [];

    /// <summary>
    /// 获取或设置方法/操作集合。
    /// </summary>
    public List<OomOperation> Operations { get; set; } = [];

    /// <summary>
    /// 获取或设置类型注释说明。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置当由 PDM 物理表或 LDM 逻辑实体转换生成时的源对象稳定标识。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 创建当前 UML 分类器的深拷贝副本。
    /// </summary>
    /// <returns>独立分类器副本。</returns>
    public OomClassifier Clone()
    {
        return new OomClassifier
        {
            Id = Id,
            Namespace = Namespace,
            DisplayName = DisplayName,
            Name = Name,
            Kind = Kind,
            PackageId = PackageId,
            NumberId = NumberId,
            PreCondition = PreCondition,
            PostCondition = PostCondition,
            Attributes = Attributes.Select(a => a.Clone()).ToList(),
            Operations = Operations.Select(o => o.Clone()).ToList(),
            Comment = Comment,
            SourceObjectId = SourceObjectId
        };
    }
}
