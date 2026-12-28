using AtomUI.Desktop.Controls;
using Avalonia.Controls;
using Modeling.Workbench.ViewModels;
using Window = AtomUI.Desktop.Controls.Window;

namespace Modeling.Workbench.Views;

/// <summary>
/// 桌面端主窗口容器（运行于 Windows、Linux 与 macOS），基于 AtomUI <see cref="Window"/> 承载共享工作台视图。
/// </summary>
public sealed partial class MainWindow : Window
{
    private bool _closingConfirmed;
    /// <summary>
    /// 初始化桌面端主窗口并加载声明式 AXAML 界面定义。
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
        Closing += ConfirmWindowClosing;
    }

    /// <summary>在更新前已完成保存或逐一确认关闭后直接关闭主窗口，不再重复弹出关闭询问。</summary>
    internal void CloseConfirmed()
    {
        _closingConfirmed = true;
        try { Close(); }
        finally { _closingConfirmed = false; }
    }

    /// <summary>窗口关闭前逐一询问仍有修改的模型。取消任一提示即留在工作台。</summary>
    private void ConfirmWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closingConfirmed || DataContext is not ModelWorkspaceViewModel workspace) return;
        if (workspace.IsWindowCloseBlocked) { e.Cancel = true; return; }
        if (!workspace.Documents.Any(doc => doc.HasUnsavedChanges)) return;
        e.Cancel = true;
        workspace.ConfirmWindowClose(CloseConfirmed);
    }
}
