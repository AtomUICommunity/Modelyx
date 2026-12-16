using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>承载模型检查结果的列表，支持鼠标双击和键盘 Enter 更正所选对象。</summary>
public sealed partial class CheckResultsView : UserControl
{
    /// <summary>加载声明式结果面板。</summary>
    public CheckResultsView() => InitializeComponent();

    /// <summary>从弹出菜单把实际右击的行交给工作台，确保右击另一行时更正其对应对象。</summary>
    private void ExecuteResultAction(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: DiagnosticItemViewModel item, Tag: string action }
            || DataContext is not WorkbenchViewModel model) return;
        model.SelectedCheckResult = item;
        switch (action)
        {
            case "open": model.CorrectCheckResultCommand.Execute(null); break;
            case "auto": model.AutoCorrectCheckResultCommand.Execute(null); break;
            case "check": model.CheckAgainCommand.Execute(null); break;
        }
    }

    /// <summary>双击具体行时按该行执行更正命令，避免沿用上一个键盘选中项。</summary>
    private void OpenResult(object? sender, TappedEventArgs e)
    {
        if (sender is Grid { DataContext: DiagnosticItemViewModel item } && DataContext is WorkbenchViewModel model)
        {
            model.SelectedCheckResult = item;
            model.CorrectCheckResultCommand.Execute(null);
            e.Handled = true;
        }
    }
}
