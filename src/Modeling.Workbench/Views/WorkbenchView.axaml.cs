using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>
/// 跨平台共享数据建模工作台主视图（供桌面端主窗口与 WebAssembly 浏览器单视图共同挂载）。
/// 视图将树节点手势转给对应命令，状态、校验及文档操作由 ViewModel 承担。
/// </summary>
public sealed partial class WorkbenchView : UserControl
{
    private Control? _lastWorkspaceFocus;

    private void FocusConnectionCancel(object? sender, RoutedEventArgs e)
    {
        if (sender is Control button) Dispatcher.UIThread.Post(() => button.Focus(), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// 初始化工作台主视图并加载声明式 AXAML 界面树。
    /// </summary>
    public WorkbenchView()
    {
        InitializeComponent();
        DiagramRowDrag.Attach(ExplorerTree, DiagramInsertLine);
        ExplorerTree.AddHandler(KeyDownEvent, HandleBrowserDeleteKey, RoutingStrategies.Tunnel);
        ExplorerResults.AddHandler(KeyDownEvent, HandleBrowserDeleteKey, RoutingStrategies.Tunnel);
        WorkspaceContents.AddHandler(GotFocusEvent, RememberWorkspaceFocus, RoutingStrategies.Bubble, handledEventsToo: true);
        WorkspaceContents.PropertyChanged += WorkspaceEnabledChanged;
        Loaded += (_, _) => WorkspaceContents.Focus();
    }

    /// <summary>记住打开属性、检查或错误窗口之前实际接受键盘输入的工作区控件。</summary>
    private void RememberWorkspaceFocus(object? sender, FocusChangedEventArgs e)
    {
        if (e.Source is Control control) _lastWorkspaceFocus = control;
    }

    /// <summary>关闭最后一层窗口后恢复焦点，列表重建导致旧行已移除时回到画布。</summary>
    private void WorkspaceEnabledChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsEnabledProperty || !WorkspaceContents.IsEnabled) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsEffectivelyVisible || !WorkspaceContents.IsEffectivelyEnabled) return;
            if (_lastWorkspaceFocus is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } previous
                && TopLevel.GetTopLevel(previous) == TopLevel.GetTopLevel(this) && previous.Focus()) return;
            if (!ErCanvas.Focus()) WorkspaceContents.Focus();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>双击树中实际命中的表或列，打开对应属性并避免同时切换该节点的展开状态。</summary>
    private void OpenBrowserPropertySheet(object? sender, TappedEventArgs e)
    {
        if (sender is Grid { DataContext: BrowserTreeNodeViewModel { HasObjectProperties: true } node }
            && DataContext is WorkbenchViewModel model)
        {
            if (node.IsProjectMember) model.OpenProjectMemberCommand.Execute(node);
            else model.OpenBrowserPropertiesCommand.Execute(node);
            e.Handled = true;
        }
    }

    /// <summary>右键菜单定位到其关联节点，不采用之前通过左键选中的其他对象。</summary>
    private void OpenBrowserContextProperties(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: BrowserTreeNodeViewModel node } && DataContext is WorkbenchViewModel model)
            model.OpenBrowserPropertiesCommand.Execute(node);
    }

    /// <summary>从树行接收 Delete，并在删除图元或整个分支之前移交键盘焦点。</summary>
    private void HandleBrowserDeleteKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || e.KeyModifiers != KeyModifiers.None) return;
        var node = sender == ExplorerResults ? (ExplorerResults.SelectedItem as BrowserSearchResult)?.Node
            : ExplorerTree.SelectedItem as BrowserTreeNodeViewModel;
        if (node != null) e.Handled = DeleteBrowserNode(node);
    }

    /// <summary>右键删除使用实际命中的行，复用键盘删除的焦点恢复。</summary>
    private void DeleteBrowserContextNode(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: BrowserTreeNodeViewModel node })
            e.Handled = DeleteBrowserNode(node);
    }

    /// <summary>命令可重建整棵树。将焦点留在持续挂载的控件上，下一次保存快捷键仍路由到工作区。</summary>
    private bool DeleteBrowserNode(BrowserTreeNodeViewModel node)
    {
        if ((!node.IsPhysicalPackage && !node.CanDeleteOrClose && !node.CanDeleteRelation) || DataContext is not WorkbenchViewModel model)
            return false;
        WorkspaceContents.Focus();
        model.DeleteBrowserNodeCommand.Execute(node);
        Dispatcher.UIThread.Post(() =>
        {
            Control browser = ExplorerResults.IsVisible ? ExplorerResults : ExplorerTree;
            if (browser.IsEffectivelyEnabled && browser.IsEffectivelyVisible) browser.Focus();
        }, DispatcherPriority.Loaded);
        return true;
    }
}
