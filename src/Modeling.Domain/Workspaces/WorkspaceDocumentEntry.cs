using Modeling.Domain.Shared;

namespace Modeling.Domain.Workspaces;

/// <summary>
/// 表示工作区中登记的单个模型文档引用条目，用于关联跨模型路径与稳定文档标识。
/// </summary>
public sealed class WorkspaceDocumentEntry
{
    /// <summary>
    /// 初始化工作区文档引用条目。
    /// </summary>
    public WorkspaceDocumentEntry()
    {
    }

    /// <summary>
    /// 获取或设置所指向模型文档的全局稳定标识。
    /// </summary>
    public string DocumentId { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置文档在工作区浏览器中的显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置文档对应的相对或虚拟存储路径，用于跨平台持久化定位。
    /// </summary>
    public string RelativePath { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该文档的模型类别（物理模型或逻辑模型）。
    /// </summary>
    public ModelKind Kind { get; set; } = ModelKind.Physical;

    /// <summary>
    /// 创建当前文档引用条目的深拷贝副本。
    /// </summary>
    /// <returns>与当前实例数据等价的独立副本。</returns>
    public WorkspaceDocumentEntry Clone()
    {
        return new WorkspaceDocumentEntry
        {
            DocumentId = DocumentId,
            DisplayName = DisplayName,
            RelativePath = RelativePath,
            Kind = Kind
        };
    }
}
