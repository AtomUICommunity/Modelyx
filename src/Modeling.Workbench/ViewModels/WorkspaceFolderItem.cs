using CommunityToolkit.Mvvm.ComponentModel;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示工作区对象浏览器（Object Browser）中的自定义目录文件夹（如 的 <c>Workspace → MSDB → NEW</c> 层级结构）。
/// </summary>
public sealed partial class WorkspaceFolderItem : ObservableObject
{
    /// <summary>
    /// 初始化工作区目录节点。
    /// </summary>
    /// <param name="name">目录名称。</param>
    /// <param name="parentFolderId">可选上级目录标识；为 <c>null</c> 表示位于 Workspace 根目录下。</param>
    public WorkspaceFolderItem(string name, string? parentFolderId = null)
    {
        Id = Guid.NewGuid().ToString("N");
        _name = name;
        ParentFolderId = parentFolderId;
    }

    /// <summary>获取目录稳定标识。</summary>
    public string Id { get; }

    /// <summary>获取或设置目录名称。</summary>
    [ObservableProperty] private string _name;

    /// <summary>获取或设置父级目录标识（为空表示顶层目录）。</summary>
    public string? ParentFolderId { get; set; }

    /// <summary>获取或设置目录在对象树中是否默认展开。</summary>
    [ObservableProperty] private bool _isExpanded = true;
}
