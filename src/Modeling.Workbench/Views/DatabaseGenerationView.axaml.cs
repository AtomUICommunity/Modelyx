using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Modeling.Workbench.Views;

/// <summary>数据库生成参数弹层。宿主保存由视图模型驱动，桌面和浏览器共享表单及键盘交互。</summary>
public sealed partial class DatabaseGenerationView : UserControl
{
    /// <summary>加载声明式数据库生成表单。</summary>
    public DatabaseGenerationView() => InitializeComponent();

    /// <summary>显示窗口后聚焦确定按钮，使 Enter 确认和 Esc 取消均由当前窗口接收。</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible)
            Dispatcher.UIThread.Post(() => { if (IsEffectivelyVisible) GenerateButton.Focus(); }, DispatcherPriority.Input);
    }
}
