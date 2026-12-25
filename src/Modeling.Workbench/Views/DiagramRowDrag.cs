using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Views;

/// <summary>对象树的图纸拖放。按下后延迟选择，避免拖动经过的图纸切换画布。</summary>
internal sealed class DiagramRowDrag(TreeView tree, Border line)
{
    private IPointer? _pointer;
    private BrowserTreeNodeViewModel? _source;
    private Point _start;
    private Point _position;
    private bool _dragging;
    private ScrollViewer? _scroll;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(45) };

    /// <summary>在树控件上处理手势，图纸行重建时无需重新绑定。</summary>
    internal static void Attach(TreeView tree, Border line)
    {
        var drag = new DiagramRowDrag(tree, line);
        tree.AddHandler(InputElement.PointerPressedEvent, drag.Press, RoutingStrategies.Tunnel);
        tree.AddHandler(InputElement.PointerMovedEvent, drag.Move, RoutingStrategies.Tunnel);
        tree.AddHandler(InputElement.PointerReleasedEvent, drag.Release, RoutingStrategies.Tunnel);
        tree.AddHandler(InputElement.KeyDownEvent, drag.KeyDown, RoutingStrategies.Tunnel);
        tree.PointerCaptureLost += drag.CaptureLost;
        drag._timer.Tick += drag.Scroll;
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (_pointer != null || e.Pointer.Type == PointerType.Touch || e.KeyModifiers != KeyModifiers.None ||
            e.GetCurrentPoint(tree).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
            RowAt(e.GetPosition(tree))?.DataContext is not BrowserTreeNodeViewModel { Owner: { } owner } source ||
            !owner.CanReorderDiagram(source, source)) return;
        tree.Focus();
        _source = source;
        _start = e.GetPosition(tree);
        _pointer = e.Pointer;
        _pointer.Capture(tree);
        e.Handled = true;
    }

    private TreeViewItem? RowAt(Point point)
    {
        if (!new Rect(tree.Bounds.Size).Contains(point) || tree.InputHitTest(point) is not Visual hit) return null;
        return hit.GetSelfAndVisualAncestors().OfType<TreeViewItem>().FirstOrDefault();
    }

    private void Move(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != _pointer) return;
        _position = e.GetPosition(tree);
        if (!_dragging && Math.Abs(_position.Y - _start.Y) < 5 && Math.Abs(_position.X - _start.X) < 5) return;
        _dragging = true;
        e.Handled = true;
        Preview();
        if (ScrollDirection() == 0) _timer.Stop();
        else _timer.Start();
    }

    private int ScrollDirection() => !new Rect(tree.Bounds.Size).Contains(_position) ? 0 :
        _position.Y < 22 ? -1 : _position.Y > tree.Bounds.Height - 22 ? 1 : 0;

    private void Scroll(object? sender, EventArgs e)
    {
        _scroll ??= tree.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (_scroll == null) return;
        _scroll.Offset += new Vector(0, ScrollDirection() * 14);
        Preview();
    }

    /// <summary>目标行上半部表示插到前面，下半部表示插到后面。</summary>
    private (BrowserTreeNodeViewModel Row, bool After)? Preview()
    {
        line.IsVisible = false;
        if (tree.Bounds.Height < 2 || _source?.Owner is not { } owner ||
            RowAt(_position) is not { DataContext: BrowserTreeNodeViewModel target } row ||
            target == _source || !owner.CanReorderDiagram(_source, target) ||
            row.TranslatePoint(default, tree) is not { } origin) return null;
        bool after = _position.Y >= origin.Y + row.Bounds.Height / 2;
        double y = origin.Y + (after ? row.Bounds.Height : 0);
        line.Margin = new Thickness(tree.Margin.Left, tree.Margin.Top + Math.Clamp(y - 1, 0, tree.Bounds.Height - 2), tree.Margin.Right, 0);
        line.IsVisible = true;
        return (target, after);
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != _pointer || _source is not { } source || e.InitialPressMouseButton != MouseButton.Left) return;
        _position = e.GetPosition(tree);
        bool click = !_dragging && RowAt(_position)?.DataContext == source;
        var drop = _dragging ? Preview() : null;
        Reset();
        e.Handled = true;
        if (click) tree.SetCurrentValue(TreeView.SelectedItemProperty, source);
        else if (drop is { } target) source.Owner?.ReorderDiagram(source, target.Row, target.After);
    }

    private void KeyDown(object? sender, KeyEventArgs e)
    {
        if (_pointer == null || e.Key != Key.Escape) return;
        Reset();
        e.Handled = true;
    }

    private void CaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (e.Pointer == _pointer) Reset();
    }

    private void Reset()
    {
        _timer.Stop();
        line.IsVisible = false;
        _dragging = false;
        _source = null;
        var pointer = _pointer;
        _pointer = null;
        if (pointer?.Captured == tree) pointer.Capture(null);
    }
}
