namespace Modeling.Domain.Workspaces;

/// <summary>
/// 表示建模工作区根对象，用于组织多个模型文档与跨图纸关联关系。
/// </summary>
public sealed class Workspace
{
    /// <summary>
    /// 初始化建模工作区实例。
    /// </summary>
    public Workspace()
    {
    }

    /// <summary>
    /// 获取或设置工作区的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置工作区的用户可读显示名称。
    /// </summary>
    public string DisplayName { get; set; } = "默认建模工作区";

    /// <summary>
    /// 获取或设置工作区下登记的模型文档条目集合。
    /// </summary>
    public List<WorkspaceDocumentEntry> Documents { get; set; } = [];

    /// <summary>
    /// 创建当前工作区对象的深拷贝副本。
    /// </summary>
    /// <returns>包含独立文档条目集合的工作区副本。</returns>
    public Workspace Clone()
    {
        return new Workspace
        {
            Id = Id,
            DisplayName = DisplayName,
            Documents = Documents.Select(entry => entry.Clone()).ToList()
        };
    }
}
