using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Modeling.Workbench.Views;

/// <summary>检查参数模态视图；键盘焦点限定在当前窗口，检查逻辑由工作台命令实现。</summary>
public sealed partial class CheckModelView : UserControl
{
    /// <summary>加载参数页和声明式命令绑定。</summary>
    public CheckModelView() => InitializeComponent();

    /// <summary>参数窗口弹出后把焦点交给确定按钮，使 Enter 执行检查、Esc 随时取消。</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible)
            Dispatcher.UIThread.Post(() => { if (IsEffectivelyVisible) ConfirmButton.Focus(); }, DispatcherPriority.Input);
    }
}
