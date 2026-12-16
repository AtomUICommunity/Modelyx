using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>
/// 全局 <c>Ctrl+K</c> 速搜与快捷命令浮层视图，支持焦点自动捕获、上下键移动与回车/双击即时执行。
/// </summary>
public sealed partial class QuickCommandPaletteView : UserControl
{
    /// <summary>初始化全局速搜与命令面板视图。</summary>
    public QuickCommandPaletteView() => InitializeComponent();

    /// <summary>浮层弹出时自动聚焦搜索输入框，便于连续键盘操作。</summary>
    /// <param name="change">依赖属性变更参数。</param>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (IsEffectivelyVisible)
                {
                    SearchInputBox.Focus();
                    SearchInputBox.SelectAll();
                }
            }, DispatcherPriority.Input);
        }
    }

    /// <summary>在搜索框内响应上下方向键切换高亮项及回车键直接执行。</summary>
    /// <param name="sender">事件发送者。</param>
    /// <param name="e">按键事件参数。</param>
    private void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not WorkbenchViewModel vm || vm.QuickPaletteResults.Count == 0)
        {
            return;
        }

        if (e.Key == Key.Down)
        {
            int idx = vm.SelectedQuickPaletteItem is null ? -1 : vm.QuickPaletteResults.IndexOf(vm.SelectedQuickPaletteItem);
            vm.SelectedQuickPaletteItem = vm.QuickPaletteResults[(idx + 1) % vm.QuickPaletteResults.Count];
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            int idx = vm.SelectedQuickPaletteItem is null ? 0 : vm.QuickPaletteResults.IndexOf(vm.SelectedQuickPaletteItem);
            int next = (idx - 1 + vm.QuickPaletteResults.Count) % vm.QuickPaletteResults.Count;
            vm.SelectedQuickPaletteItem = vm.QuickPaletteResults[next];
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            vm.ExecuteQuickPaletteItemCommand.Execute(vm.SelectedQuickPaletteItem);
            e.Handled = true;
        }
    }

    /// <summary>双击列表项时立即执行或跳转至对应对象。</summary>
    /// <param name="sender">事件发送者。</param>
    /// <param name="e">双击事件参数。</param>
    private void OnResultsDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is WorkbenchViewModel vm && vm.SelectedQuickPaletteItem is not null)
        {
            vm.ExecuteQuickPaletteItemCommand.Execute(vm.SelectedQuickPaletteItem);
        }
    }
}
