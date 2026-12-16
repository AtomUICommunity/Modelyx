using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>为文件对话框设置初始键盘焦点，使取消或确认不依赖鼠标。</summary>
public sealed partial class FileDialogsView : UserControl
{
    /// <summary>加载声明式文件对话框。</summary>
    public FileDialogsView() => InitializeComponent();

    /// <summary>显示时激活模型名或消息按钮，避免键盘输入传到背景画布。</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != IsVisibleProperty || !IsVisible) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsEffectivelyVisible || DataContext is not WorkbenchViewModel vm) return;
            if (vm.IsNewModelOpen) { ModelNameBox.Focus(); ModelNameBox.SelectAll(); }
            else if (vm.IsProjectDirectorySelectionOpen) DirectoryProjectList.Focus();
            else if (vm.IsCloseConfirmation) SaveButton.Focus();
            else DismissButton.Focus();
        }, DispatcherPriority.Loaded);
    }
}
