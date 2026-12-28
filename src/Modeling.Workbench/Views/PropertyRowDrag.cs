using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Modeling.Workbench.Views;

/// <summary>表列和概念属性共用拖动手柄。拖动期间绘制清晰的蓝色插入引导线，松开时才提交排序。</summary>
internal static class PropertyRowDrag
{
    private static readonly IBrush DropIndicatorBrush = new SolidColorBrush(Color.Parse("#3B82F6"));

    /// <summary>开始行拖拽排序并在目标行上/下边缘渲染插入位置指示线。</summary>
    /// <typeparam name="T">行视图模型类型。</typeparam>
    /// <param name="list">承载行的列表控件。</param>
    /// <param name="press">按下拖动手柄时的指针事件。</param>
    /// <param name="row">被拖动的源行。</param>
    /// <param name="move">松开后将源行移动到目标行的回调。</param>
    public static void Begin<T>(ListBox list, PointerPressedEventArgs press, T row, Action<T, T> move) where T : class
    {
        if (!press.GetCurrentPoint(list).Properties.IsLeftButtonPressed) return;
        var pointer = press.Pointer;
        list.Focus();
        list.SelectedItem = row;
        pointer.Capture(list);

        ListBoxItem? sourceContainer = FindContainer(list, row);
        double originalOpacity = sourceContainer?.Opacity ?? 1.0;
        if (sourceContainer is not null) sourceContainer.Opacity = 0.45;

        ListBoxItem? highlighted = null;
        IBrush? savedBorderBrush = null;
        Thickness savedBorderThickness = default;

        list.AddHandler(InputElement.PointerMovedEvent, Preview, RoutingStrategies.Tunnel);
        list.AddHandler(InputElement.PointerReleasedEvent, Finish, RoutingStrategies.Tunnel);
        list.PointerCaptureLost += Cancel;
        press.Handled = true;

        /// <summary>根据指针位置定位命中的目标行及其视觉容器。</summary>
        (T? Target, ListBoxItem? Container) RowAt(PointerEventArgs e)
        {
            if (!new Rect(list.Bounds.Size).Contains(e.GetPosition(list))) return (null, null);
            foreach (var item in list.GetVisualDescendants().OfType<ListBoxItem>())
            {
                if (item.DataContext is T target && new Rect(item.Bounds.Size).Contains(e.GetPosition(item)))
                    return (target, item);
            }
            return (null, null);
        }

        /// <summary>清除上一个目标行上的插入引导线样式。</summary>
        void ClearIndicator()
        {
            if (highlighted is null) return;
            highlighted.BorderBrush = savedBorderBrush;
            highlighted.BorderThickness = savedBorderThickness;
            highlighted = null;
        }

        /// <summary>根据源行与目标行的相对顺序，在目标行上缘或下缘绘制蓝色插入线。</summary>
        void UpdateIndicator(T? target, ListBoxItem? container)
        {
            if (ReferenceEquals(container, highlighted)) return;
            ClearIndicator();
            if (container is null || target is null || ReferenceEquals(target, row)) return;
            int fromIndex = IndexOfRow(list, row);
            int toIndex = IndexOfRow(list, target);
            highlighted = container;
            savedBorderBrush = container.BorderBrush;
            savedBorderThickness = container.BorderThickness;
            container.BorderBrush = DropIndicatorBrush;
            container.BorderThickness = toIndex < fromIndex ? new Thickness(0, 2, 0, 0) : new Thickness(0, 0, 0, 2);
        }

        void Preview(object? sender, PointerEventArgs e)
        {
            if (e.Pointer != pointer) return;
            var (target, container) = RowAt(e);
            UpdateIndicator(target, container);
            e.Handled = true;
        }

        void Finish(object? sender, PointerReleasedEventArgs e)
        {
            if (e.Pointer != pointer) return;
            var (target, _) = RowAt(e);
            Detach();
            pointer.Capture(null);
            if (target != null && !ReferenceEquals(target, row)) move(row, target);
            e.Handled = true;
        }

        void Cancel(object? sender, PointerCaptureLostEventArgs e)
        {
            if (e.Pointer == pointer) Detach();
        }

        void Detach()
        {
            ClearIndicator();
            if (sourceContainer is not null) sourceContainer.Opacity = originalOpacity;
            list.RemoveHandler(InputElement.PointerMovedEvent, Preview);
            list.RemoveHandler(InputElement.PointerReleasedEvent, Finish);
            list.PointerCaptureLost -= Cancel;
            list.SelectedItem = row;
        }
    }

    /// <summary>在列表视觉树中查找指定数据项对应的容器控件。</summary>
    private static ListBoxItem? FindContainer<T>(ListBox list, T row) where T : class =>
        list.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault(i => ReferenceEquals(i.DataContext, row));

    /// <summary>返回指定行在列表数据源中的索引。</summary>
    private static int IndexOfRow<T>(ListBox list, T row) where T : class
    {
        if (list.ItemsSource is System.Collections.IList items) return items.IndexOf(row);
        int idx = 0;
        if (list.ItemsSource is not null)
        {
            foreach (var item in list.ItemsSource)
            {
                if (ReferenceEquals(item, row)) return idx;
                idx++;
            }
        }
        return -1;
    }
}
