using AtomUI.Desktop.Controls;
using Avalonia.Controls;
using Avalonia.Threading;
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

    /// <summary>窗口关闭前逐一询问仍有修改的模型。取消任一提示即留在工作台。</summary>
    private void ConfirmWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closingConfirmed || DataContext is not ModelWorkspaceViewModel workspace) return;
        if (workspace.ActiveDocument is { } active
            && (active.IsFileDialogOpen || active.IsCheckModelOpen || active.IsTablePropertiesOpen || active.IsConnectionEditOpen || active.IsObjectPropertiesOpen || active.IsDatabaseGenerationOpen || active.PrintPreview.IsOpen))
        {
            e.Cancel = true;
            return;
        }
        var dirty = workspace.Documents.Where(doc => doc.HasUnsavedChanges).ToArray();
        if (dirty.Length == 0) return;
        e.Cancel = true;
        ConfirmNext(0);

        // 每个继续回调只在用户成功保存或明确放弃该模型的修改后触发。
        void ConfirmNext(int index)
        {
            if (index == dirty.Length)
            {
                _closingConfirmed = true;
                Dispatcher.UIThread.Post(Close);
                return;
            }
            workspace.Open(dirty[index]);
            dirty[index].ConfirmClose(() => ConfirmNext(index + 1));
        }
    }
}
