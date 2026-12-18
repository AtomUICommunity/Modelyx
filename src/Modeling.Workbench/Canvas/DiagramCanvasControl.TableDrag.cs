using System.Windows.Input;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;

namespace Modeling.Workbench.Canvas;

public sealed record CanvasColumnMove(string TableId, string ColumnId, string TargetColumnId);
public sealed record CanvasReconnect(string EdgeSymbolId, bool MoveSource, string DestinationSymbolId);

public sealed partial class DiagramCanvasControl
{
    public static readonly StyledProperty<ICommand?> MoveColumnCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(MoveColumnCommand));
    public static readonly StyledProperty<ICommand?> ReconnectCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(ReconnectCommand));

    public ICommand? MoveColumnCommand
    {
        get => GetValue(MoveColumnCommandProperty);
        set => SetValue(MoveColumnCommandProperty, value);
    }

    public ICommand? ReconnectCommand
    {
        get => GetValue(ReconnectCommandProperty);
        set => SetValue(ReconnectCommandProperty, value);
    }

    private (CanvasTableNode Table, int Index)? _columnDrag;
    private (CanvasForeignKeyEdge Edge, bool Source, Point Fixed)? _endpointDrag;
    private Point _tableDragPoint;

    private static int ColumnAt(CanvasTableNode node, Point point)
    {
        var rect = ComputeTableRect(node);
        int index = (int)Math.Floor((point.Y - rect.Y - HeaderHeight - 4) / RowHeight);
        return rect.Contains(point) && index >= 0 && index < node.Columns.Count ? index : -1;
    }

    private bool BeginColumnDrag(string symbolId, Point point, IPointer pointer)
    {
        if (MoveColumnCommand is null || _multiSelectedIds.Count > 1 ||
            Nodes?.FirstOrDefault(n => n.SymbolId == symbolId) is not { } node || node.Columns.Count < 2) return false;
        int index = ColumnAt(node, point);
        if (index < 0) return false;
        _columnDrag = (node, index);
        _tableDragPoint = point;
        pointer.Capture(this);
        return true;
    }

    private bool BeginEndpointDrag(Point point, IPointer pointer)
    {
        if (ReconnectCommand is null) return false;
        foreach (var edge in Edges ?? [])
        {
            if (!edge.IsSelected || !TryGetSymbolRect(edge.SourceSymbolId, out var source) ||
                !TryGetSymbolRect(edge.TargetSymbolId, out var target)) continue;
            var path = GetEdgePath(edge, source, target, edge.BendPoints, DisplayPreferences);
            if (path.Count < 2) continue;
            double start = double.Hypot(path[0].X - point.X, path[0].Y - point.Y);
            double end = double.Hypot(path[^1].X - point.X, path[^1].Y - point.Y);
            if (Math.Min(start, end) > 8 / DiagramViewport.NormalizeZoom(ZoomLevel)) continue;
            _endpointDrag = (edge, start <= end, start <= end ? path[^1] : path[0]);
            _tableDragPoint = point;
            pointer.Capture(this);
            return true;
        }
        return false;
    }

    private void DrawTableDrag(DrawingContext context)
    {
        if (_columnDrag == null && _endpointDrag == null) return;
        var pen = new Pen(Brushes.DodgerBlue, 2);
        if (_columnDrag is { } drag && ColumnAt(drag.Table, _tableDragPoint) is var index && index >= 0)
        {
            var rect = ComputeTableRect(drag.Table);
            double y = rect.Y + HeaderHeight + 4 + (index > drag.Index ? index + 1 : index) * RowHeight;
            context.DrawLine(pen, new Point(rect.Left, y), new Point(rect.Right, y));
        }
        if (_endpointDrag is { } endpoint)
        {
            context.DrawLine(pen, endpoint.Fixed, _tableDragPoint);
            string? hit = HitTestTopmostSymbolOrAnnotation(_tableDragPoint);
            if (Nodes?.FirstOrDefault(n => n.SymbolId == hit) is { } node)
                context.DrawRectangle(null, pen, ComputeTableRect(node));
        }
    }

    private bool FinishTableDrag(PointerReleasedEventArgs e)
    {
        var column = _columnDrag;
        var endpoint = _endpointDrag;
        if (column is null && endpoint is null) return false;
        _columnDrag = null;
        _endpointDrag = null;
        Point point = ScreenToWorld(e.GetPosition(this));
        e.Pointer.Capture(null);
        InvalidateVisual();
        if (ActiveTool != CanvasToolMode.Pointer) return true;
        var hit = HitTestTopmostSymbolOrAnnotation(point);
        if (column is { } drag && hit == drag.Table.SymbolId && Nodes?.Contains(drag.Table) == true)
        {
            int index = ColumnAt(drag.Table, point);
            if (index >= 0 && index != drag.Index)
            {
                var request = new CanvasColumnMove(drag.Table.TableId, drag.Table.Columns[drag.Index].ColumnId,
                    drag.Table.Columns[index].ColumnId);
                if (MoveColumnCommand?.CanExecute(request) == true) MoveColumnCommand.Execute(request);
            }
        }
        if (endpoint is { } link && Edges?.Contains(link.Edge) == true && hit != null &&
            hit != (link.Source ? link.Edge.SourceSymbolId : link.Edge.TargetSymbolId) && Nodes?.Any(n => n.SymbolId == hit) == true)
        {
            var request = new CanvasReconnect(link.Edge.SymbolId, link.Source, hit);
            if (ReconnectCommand?.CanExecute(request) == true) ReconnectCommand.Execute(request);
        }
        return true;
    }
}
