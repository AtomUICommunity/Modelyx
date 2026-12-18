using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>实体属性视图处理初始焦点和编辑行选择，数据与提交逻辑位于视图模型。</summary>
public sealed partial class ConceptualEntityPropertiesView : UserControl
{
    /// <summary>在页签完成布局后聚焦实体名称或初选的属性列表。</summary>
    public ConceptualEntityPropertiesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ConceptualEntityPropertiesViewModel model)
                Dispatcher.UIThread.Post(() =>
                {
                    if (DataContext != model || !IsEffectivelyVisible) return;
                    if (model.SelectedTab == 0) { EntityName.Focus(); EntityName.SelectAll(); }
                    else AttributeList.Focus();
                }, DispatcherPriority.Loaded);
        };
    }

    private void BeginAttributeDrag(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { DataContext: ConceptualAttributeDraftViewModel row } && DataContext is ConceptualEntityPropertiesViewModel model)
            PropertyRowDrag.Begin(AttributeList, e, row, model.MoveAttributeTo);
    }

    /// <summary>点击行内输入框时同步当前行，确保删除和移动命令作用于实际编辑行。</summary>
    private void SelectRowOnFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is Grid { DataContext: ConceptualAttributeDraftViewModel row } && DataContext is ConceptualEntityPropertiesViewModel vm)
            vm.SelectedAttribute = row;
    }

    /// <summary>应用后按钮将禁用，保持键盘确认及取消可用。</summary>
    private void KeepFocusOnApply(object? sender, RoutedEventArgs e) => AcceptButton.Focus();
}
