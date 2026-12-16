namespace Modeling.Domain.Workspace;

/// <summary>
/// 表示 多模型工作空间（<c>.sws</c>）配置，保存打开的模型列表与当前活动模型索引。
/// </summary>
public sealed class WorkspaceFileModel
{
    /// <summary>
    /// 初始化工作空间配置实例。
    /// </summary>
    public WorkspaceFileModel()
    {
    }

    /// <summary>
    /// 获取或设置工作空间名称。
    /// </summary>
    public string Name { get; set; } = "Workspace";

    /// <summary>
    /// 获取或设置当前激活模型在 <see cref="Models"/> 中的索引。
    /// </summary>
    public int ActiveModelIndex { get; set; }

    /// <summary>
    /// 获取或设置工作空间内登记的模型文件集合。
    /// </summary>
    public List<WorkspaceModelEntry> Models { get; set; } = [];

    /// <summary>
    /// 获取或设置工作空间对象浏览器中定义的多级目录路径集合（使用 <c>/</c> 分隔，含尚未挂载模型的空目录）。
    /// </summary>
    public List<string> Folders { get; set; } = [];
}
