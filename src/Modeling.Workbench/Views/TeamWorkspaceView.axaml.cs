using Avalonia.Controls;

namespace Modeling.Workbench.Views;

/// <summary>加载团队窗口的声明式布局，交互由团队工作区视图模型处理。</summary>
public sealed partial class TeamWorkspaceView : UserControl
{
    /// <summary>加载团队工作区的界面资源。</summary>
    public TeamWorkspaceView() => InitializeComponent();
}
