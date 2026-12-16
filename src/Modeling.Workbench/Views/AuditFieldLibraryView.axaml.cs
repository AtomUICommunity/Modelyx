using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Modeling.Workbench.Views;

/// <summary>审计字段库的编辑浮层，名称、类型、可空性及增删命令均绑定到维护草稿。</summary>
public sealed partial class AuditFieldLibraryView : UserControl
{
    /// <summary>加载字段库的声明式视图。</summary>
    public AuditFieldLibraryView() => InitializeComponent();

    /// <summary>删除行时其按钮会随之离开可视树；将键盘焦点交还给添加按钮以继续 Tab 或 Esc 操作。</summary>
    private void OnDeleteFieldClick(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (IsEffectivelyVisible && AddFieldButton.IsEffectivelyEnabled)
                AddFieldButton.Focus();
        }, DispatcherPriority.Input);
    }

    /// <summary>独立打开或从向导进入时将键盘焦点带到维护窗口，支持 Tab 编辑、Esc 取消。</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible)
            Dispatcher.UIThread.Post(() => { if (IsEffectivelyVisible) Focus(); }, DispatcherPriority.Input);
    }
}
