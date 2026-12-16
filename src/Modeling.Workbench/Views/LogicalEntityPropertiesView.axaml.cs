using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>逻辑实体属性视图，在浏览器或检查结果打开时聚焦相应页签。</summary>
public sealed partial class LogicalEntityPropertiesView : UserControl
{
    /// <summary>初始化声明式页面与焦点。</summary>
    public LogicalEntityPropertiesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is LogicalEntityPropertiesViewModel vm)
                Dispatcher.UIThread.Post(() =>
                {
                    if (DataContext != vm || !IsEffectivelyVisible) return;
                    if (vm.SelectedTab == 0) { EntityName.Focus(); EntityName.SelectAll(); }
                    else if (vm.SelectedTab == 1) AttributeList.Focus();
                    else IdentifierList.Focus();
                }, DispatcherPriority.Loaded);
        };
    }

    /// <summary>应用后即使按钮被禁用也可通过 Esc 关闭。</summary>
    private void KeepFocusOnApply(object? sender, RoutedEventArgs e) => AcceptButton.Focus();
}
