using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>提供纸张设置和打印预览的声明式工作台窗口内容。</summary>
public sealed partial class DiagramPrintView : UserControl
{
    private TextBox? _pageTextInput;

    /// <summary>初始化视图控件树和绑定。</summary>
    public DiagramPrintView() => InitializeComponent();

    /// <summary>记住最后获得焦点的模板输入框，使变量按钮可以按光标位置插入文字。</summary>
    /// <param name="sender">获得焦点的输入框。</param>
    /// <param name="e">焦点路由事件参数。</param>
    private void RememberPageTextInput(object? sender, FocusChangedEventArgs e)
    {
        if (sender is TextBox input && DataContext is DiagramPrintViewModel print)
        {
            _pageTextInput = input;
            print.IsEditingPageNumber = input == PageNumberInput;
        }
    }

    /// <summary>用打印变量替换输入框中的选区，并将焦点和光标送回输入框。</summary>
    /// <param name="sender">提供变量名称的按钮。</param>
    /// <param name="e">按钮点击的路由事件参数。</param>
    private void InsertPageVariable(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string token } && DataContext is DiagramPrintViewModel print)
        {
            TextBox input = print.IsEditingPageNumber ? PageNumberInput : _pageTextInput == FooterInput ? FooterInput : HeaderInput;
            input.Focus();
            input.SelectedText = token;
        }
    }

    /// <summary>导出按钮暂时禁用或取消按钮隐藏之前，将键盘焦点保留在预览内。</summary>
    /// <param name="sender">即将执行导出或取消操作的按钮。</param>
    /// <param name="e">按钮点击的路由事件参数。</param>
    private void KeepFocusInPreview(object? sender, RoutedEventArgs e) => CloseButton.Focus();
}
