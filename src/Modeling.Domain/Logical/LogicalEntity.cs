namespace Modeling.Domain.Logical;

/// <summary>
/// 表示逻辑数据模型中的业务实体对象，包含业务属性与标识符，可正向映射为物理数据表并保留溯源关系。
/// </summary>
public sealed class LogicalEntity
{
    /// <summary>
    /// 初始化逻辑实体实例。
    /// </summary>
    public LogicalEntity()
    {
    }

    /// <summary>
    /// 获取或设置逻辑实体的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置实体的业务显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置实体的编码标识符。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置实体的业务描述注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>是否为此实体生成物理表。关闭时仍可向继承体系提供属性。</summary>
    public bool Generated { get; set; } = true;

    /// <summary>
    /// 获取或设置实体包含的有序逻辑属性列表。
    /// </summary>
    public List<LogicalAttribute> Attributes { get; set; } = [];

    /// <summary>
    /// 获取或设置实体定义的标识符列表（包含主标识符及备用唯一标识符）。
    /// </summary>
    public List<LogicalIdentifier> Identifiers { get; set; } = [];

    /// <summary>
    /// 获取或设置由概念实体（CDM）转换或 .ldm 文件导入时的源对象稳定标识，用于跨模型血缘追溯。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 获取当前实体的主标识符；若未定义则返回 <c>null</c>。
    /// </summary>
    /// <returns>主标识符对象或 <c>null</c>。</returns>
    public LogicalIdentifier? GetPrimaryIdentifier()
    {
        return Identifiers.FirstOrDefault(identifier => identifier.IsPrimary);
    }

    /// <summary>
    /// 创建当前逻辑实体的深拷贝副本。
    /// </summary>
    /// <returns>包含独立属性与标识符集合的逻辑实体副本。</returns>
    public LogicalEntity Clone()
    {
        return new LogicalEntity
        {
            Id = Id,
            DisplayName = DisplayName,
            Code = Code,
            Comment = Comment,
            Generated = Generated,
            Attributes = Attributes.Select(attribute => attribute.Clone()).ToList(),
            Identifiers = Identifiers.Select(identifier => identifier.Clone()).ToList(),
            SourceObjectId = SourceObjectId
        };
    }
}
