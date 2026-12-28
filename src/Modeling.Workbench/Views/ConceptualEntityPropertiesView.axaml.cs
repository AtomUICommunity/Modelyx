using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>实体属性视图处理初始焦点、新增行自动聚焦和行内键盘导航，数据与提交逻辑位于视图模型。</summary>
public sealed partial class ConceptualEntityPropertiesView : UserControl
{
    private ConceptualEntityPropertiesViewModel? _attachedModel;

    /// <summary>初始化实体属性视图并挂接视图模型焦点回调。</summary>
    public ConceptualEntityPropertiesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_attachedModel is not null)
                _attachedModel.FocusRowRequested -= OnFocusRowRequested;

            _attachedModel = DataContext as ConceptualEntityPropertiesViewModel;
            if (_attachedModel is { } model)
            {
                model.FocusRowRequested += OnFocusRowRequested;
                Dispatcher.UIThread.Post(() =>
                {
                    if (DataContext != model || !IsEffectivelyVisible) return;
                    if (model.SelectedTab == 0) { EntityName.Focus(); EntityName.SelectAll(); }
                    else AttributeList.Focus();
                }, DispatcherPriority.Loaded);
            }
        };
    }

    /// <summary>新增或复制属性行后自动滚动并聚焦全选对应行的字段名称输入框。</summary>
    /// <param name="row">需要聚焦的目标属性草稿行。</param>
    private void OnFocusRowRequested(ConceptualAttributeDraftViewModel row)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsEffectivelyVisible) return;
            AttributeList.ScrollIntoView(row);
            var container = AttributeList.GetVisualDescendants()
                .OfType<ListBoxItem>()
                .FirstOrDefault(item => ReferenceEquals(item.DataContext, row));
            var nameBox = container?.GetVisualDescendants()
                .OfType<TextBox>()
                .FirstOrDefault(tb => tb.Name == "RowNameBox");
            if (nameBox is not null)
            {
                nameBox.Focus();
                nameBox.SelectAll();
            }
        }, DispatcherPriority.Loaded);
    }

    /// <summary>展开复用速搜浮层后自动聚焦搜索输入框，支持即打即搜。</summary>
    private void OnReusePopupOpened(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            ReuseSearchBox.Focus();
            ReuseSearchBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    /// <summary>在表格行输入框中按 Enter 时向前跳转到下一输入单元格或下一行，避免误关闭整个弹窗。</summary>
    private void OnRowInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
        if (sender is not TextBox current) return;
        var rowInputs = AttributeList.GetVisualDescendants()
            .OfType<TextBox>()
            .Where(tb => tb.IsVisible && tb.IsEnabled)
            .ToList();
        int idx = rowInputs.IndexOf(current);
        if (idx >= 0 && idx + 1 < rowInputs.Count)
        {
            rowInputs[idx + 1].Focus();
            rowInputs[idx + 1].SelectAll();
            e.Handled = true;
        }
    }

    private void BeginAttributeDrag(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { DataContext: ConceptualAttributeDraftViewModel row } && DataContext is ConceptualEntityPropertiesViewModel model)
            PropertyRowDrag.Begin(AttributeList, e, row, model.MoveAttributeTo);
    }

    /// <summary>点击行内输入框时同步当前行，确保删除、复制和移动命令作用于实际编辑行。</summary>
    private void SelectRowOnFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is Grid { DataContext: ConceptualAttributeDraftViewModel row } && DataContext is ConceptualEntityPropertiesViewModel vm)
            vm.SelectedAttribute = row;
    }

    /// <summary>应用后按钮将禁用，保持键盘确认及取消可用。</summary>
    private void KeepFocusOnApply(object? sender, RoutedEventArgs e) => AcceptButton.Focus();
}
