using Modeling.Domain.Shared;

namespace Modeling.Domain.Workspace;

/// <summary>
/// 表示 工作空间（<c>.sws</c>）中记录的单个模型条目。
/// </summary>
public sealed class WorkspaceModelEntry
{
    /// <summary>
    /// 初始化工作空间模型条目实例。
    /// </summary>
    public WorkspaceModelEntry()
    {
    }

    /// <summary>
    /// 获取或设置模型显示名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模型文件的相对或绝对路径（对应源文件 <c>URL</c> 属性）。
    /// </summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模型类型。
    /// </summary>
    public ModelKind Kind { get; set; } = ModelKind.Physical;

    /// <summary>
    /// 获取或设置模型稳定标识（对应源文件 <c>ID</c> GUID 属性）。
    /// </summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该条目在对象浏览器中是否默认展开。
    /// </summary>
    public bool IsExpanded { get; set; } = true;

    /// <summary>
    /// 获取或设置该模型在工作区对象浏览器中所属的多级目录路径（使用 <c>/</c> 分隔，如 <c>MSDB/NEW</c>；为空表示位于工作区根目录）。
    /// </summary>
    public string FolderPath { get; set; } = string.Empty;
}
