using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Modeling.Workbench.Views;

/// <summary>表列和概念属性共用拖动手柄。预览只改变选中行，松开时才移动草稿。</summary>
internal static class PropertyRowDrag
{
    public static void Begin<T>(ListBox list, PointerPressedEventArgs press, T row, Action<T, T> move) where T : class
    {
        if (!press.GetCurrentPoint(list).Properties.IsLeftButtonPressed) return;
        var pointer = press.Pointer;
        list.Focus();
        list.SelectedItem = row;
        pointer.Capture(list);
        list.AddHandler(InputElement.PointerMovedEvent, Preview, RoutingStrategies.Tunnel);
        list.AddHandler(InputElement.PointerReleasedEvent, Finish, RoutingStrategies.Tunnel);
        list.PointerCaptureLost += Cancel;
        press.Handled = true;

        T? RowAt(PointerEventArgs e)
        {
            if (!new Rect(list.Bounds.Size).Contains(e.GetPosition(list))) return null;
            foreach (var item in list.GetVisualDescendants().OfType<ListBoxItem>())
                if (item.DataContext is T target && new Rect(item.Bounds.Size).Contains(e.GetPosition(item)))
                    return target;
            return null;
        }

        void Preview(object? sender, PointerEventArgs e)
        {
            if (e.Pointer != pointer) return;
            list.SelectedItem = RowAt(e) ?? row;
            e.Handled = true;
        }

        void Finish(object? sender, PointerReleasedEventArgs e)
        {
            if (e.Pointer != pointer) return;
            var target = RowAt(e);
            Detach();
            pointer.Capture(null);
            if (target != null) move(row, target);
            e.Handled = true;
        }

        void Cancel(object? sender, PointerCaptureLostEventArgs e)
        {
            if (e.Pointer == pointer) Detach();
        }

        void Detach()
        {
            list.RemoveHandler(InputElement.PointerMovedEvent, Preview);
            list.RemoveHandler(InputElement.PointerReleasedEvent, Finish);
            list.PointerCaptureLost -= Cancel;
            list.SelectedItem = row;
        }
    }
}
