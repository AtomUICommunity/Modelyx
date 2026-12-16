using Avalonia.Controls;

namespace Modeling.Workbench.Views;

/// <summary>桌面和浏览器共享的工作区容器，绑定当前活动文档。</summary>
public sealed partial class WorkspaceView : UserControl
{
    /// <summary>加载工作区视图资源。</summary>
    public WorkspaceView() => InitializeComponent();
}
