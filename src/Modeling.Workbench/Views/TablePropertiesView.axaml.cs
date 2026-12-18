using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>表属性视图，仅处理打开时的初始焦点及编辑单元格与所选行的联动。</summary>
public sealed partial class TablePropertiesView : UserControl
{
    /// <summary>初始化声明式视图，打开时待页签布局完成后将键盘焦点送入窗口。</summary>
    public TablePropertiesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is TablePropertiesViewModel model)
                Dispatcher.UIThread.Post(() =>
                {
                    if (DataContext != model || !IsEffectivelyVisible) return;
                    if (model.SelectedTab == 0) { TableName.Focus(); TableName.SelectAll(); }
                    else if (model.SelectedTab == 1) ColumnList.Focus();
                    else AcceptButton.Focus();
                }, DispatcherPriority.Loaded);
        };
    }

    private TablePropertyColumnViewModel? _draggedColumn;

    private void BeginColumnDrag(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(ColumnList).Properties.IsLeftButtonPressed ||
            sender is not Border { DataContext: TablePropertyColumnViewModel row }) return;
        ColumnList.Focus();
        e.Pointer.Capture(ColumnList);
        _draggedColumn = row;
        ColumnList.SelectedItem = row;
        e.Handled = true;
    }

    private TablePropertyColumnViewModel? ColumnAt(PointerEventArgs e)
    {
        var point = e.GetPosition(ColumnList);
        if (!new Rect(ColumnList.Bounds.Size).Contains(point)) return null;
        foreach (var item in ColumnList.GetVisualDescendants().OfType<ListBoxItem>())
            if (item.DataContext is TablePropertyColumnViewModel row &&
                new Rect(item.Bounds.Size).Contains(e.GetPosition(item))) return row;
        return null;
    }

    private void PreviewColumnDrag(object? sender, PointerEventArgs e)
    {
        if (_draggedColumn is null) return;
        ColumnList.SelectedItem = ColumnAt(e) ?? _draggedColumn;
        e.Handled = true;
    }

    private void FinishColumnDrag(object? sender, PointerReleasedEventArgs e)
    {
        if (_draggedColumn is not { } row) return;
        var target = ColumnAt(e);
        _draggedColumn = null;
        e.Pointer.Capture(null);
        ColumnList.SelectedItem = row;
        if (target != null && DataContext is TablePropertiesViewModel model)
            model.MoveColumn(row, target);
        e.Handled = true;
    }

    private void CancelColumnDrag(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_draggedColumn is { } row) ColumnList.SelectedItem = row;
        _draggedColumn = null;
    }

    /// <summary>鼠标或键盘进入内嵌编辑器时，使插入、删除操作始终针对其所在行。</summary>
    private void SelectColumnOnFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is Grid { DataContext: TablePropertyColumnViewModel row }
            && DataContext is TablePropertiesViewModel model)
            model.SelectedColumn = row;
    }

    /// <summary>应用成功后应用按钮会禁用，先将焦点交给确定按钮，使 Esc 和 Enter 可以继续使用。</summary>
    private void KeepFocusOnApply(object? sender, RoutedEventArgs e) => AcceptButton.Focus();
}
