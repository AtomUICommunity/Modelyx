namespace Modeling.Domain.ProjectModel;

/// <summary>
/// 表示项目（.prj）内两个模型文档之间的生成或引用依赖链接（对应 <c>DependencyLink</c>）。
/// </summary>
public sealed class ProjectDependencyLink
{
    /// <summary>
    /// 初始化项目依赖链接实例。
    /// </summary>
    public ProjectDependencyLink()
    {
    }

    /// <summary>
    /// 获取或设置依赖链接的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>缺少 ObjectID 时用于定位源文件依赖定义的 XML 文档内标识。</summary>
    public string? SourceXmlId { get; set; }

    /// <summary>
    /// 获取或设置上游影响源模型节点稳定标识（InfluentObject）。
    /// </summary>
    public string SourceDocumentId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置下游依赖目标模型节点稳定标识（DependentObject）。
    /// </summary>
    public string TargetDocumentId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置依赖类型描述（例如“生成”、“引用”、“追溯”）。
    /// </summary>
    public string DependencyType { get; set; } = "生成";

    /// <summary>
    /// 创建当前项目依赖链接的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public ProjectDependencyLink Clone()
    {
        return new ProjectDependencyLink
        {
            Id = Id,
            SourceXmlId = SourceXmlId,
            SourceDocumentId = SourceDocumentId,
            TargetDocumentId = TargetDocumentId,
            DependencyType = DependencyType
        };
    }
}
