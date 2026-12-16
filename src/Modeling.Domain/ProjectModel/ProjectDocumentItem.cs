using Modeling.Domain.Shared;

namespace Modeling.Domain.ProjectModel;

/// <summary>
/// 表示 项目模型（.prj）中登记的单个模型文档节点，用于绘制项目级多模型依赖图与影响分析。
/// </summary>
public sealed class ProjectDocumentItem
{
    /// <summary>
    /// 初始化项目模型文档节点实例。
    /// </summary>
    public ProjectDocumentItem()
    {
    }

    /// <summary>
    /// 获取或设置项目文档节点的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置文档名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置文档相对位置或文件名（例如 <c>project.pdm</c>、<c>project.cdm</c>）。
    /// </summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置文档模型类别。
    /// </summary>
    public ModelKind Kind { get; set; } = ModelKind.Physical;

    /// <summary>
    /// 获取或设置对应的源 XML ObjectID。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>导入时的 XML 定义标识，用于在缺少 ObjectID 的旧文件中定位条目。</summary>
    public string? SourceXmlId { get; set; }

    /// <summary>项目浏览器中由外至内的原生文件夹名称。</summary>
    public string[] FolderPath { get; set; } = [];

    /// <summary>
    /// 创建当前项目文档节点的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public ProjectDocumentItem Clone()
    {
        return new ProjectDocumentItem
        {
            Id = Id,
            Name = Name,
            Location = Location,
            Kind = Kind,
            SourceObjectId = SourceObjectId,
            SourceXmlId = SourceXmlId,
            FolderPath = [.. FolderPath]
        };
    }
}
