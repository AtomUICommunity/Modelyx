using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>流程节点和 UML 分类器的共享属性窗口，负责窗口焦点与默认按钮。</summary>
public sealed partial class ModelObjectPropertiesView : UserControl
{
    /// <summary>初始化属性窗口，在指定页完成布局后定位键盘焦点。</summary>
    public ModelObjectPropertiesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ModelObjectPropertiesViewModel vm)
                Dispatcher.UIThread.Post(() =>
                {
                    if (DataContext != vm || !IsEffectivelyVisible) return;
                    if (vm.SelectedTab == 0) { ObjectName.Focus(); ObjectName.SelectAll(); }
                    else AcceptButton.Focus();
                }, DispatcherPriority.Loaded);
        };
    }

    /// <summary>应用按钮禁用前保持焦点在窗口，Esc 可继续取消。</summary>
    private void KeepFocusOnApply(object? sender, RoutedEventArgs args) => AcceptButton.Focus();
}
