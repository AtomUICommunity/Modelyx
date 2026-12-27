using System.Windows.Input;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Modeling.Domain.Diagrams;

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

    private sealed record RowDrag(string SymbolId, string OwnerId, Rect Card, double Height,
        int Index, int Count, Func<int, string> IdAt, Func<bool> IsCurrent)
    {
        public int RowAt(Point point)
        {
            int index = (int)Math.Floor((point.Y - Card.Y - HeaderHeight - 4) / Height);
            return Card.Contains(point) && index >= 0 && index < Count ? index : -1;
        }
    }

    private sealed record EndpointDrag(string SymbolId, string OriginalNode, string FixedNode, bool Source,
        Point Fixed, bool Conceptual, Func<bool> IsCurrent);

    private RowDrag? _columnDrag;
    private EndpointDrag? _endpointDrag;
    private Point _tableDragPoint;

    private bool BeginColumnDrag(string symbolId, Point point, IPointer pointer)
    {
        if (MoveColumnCommand is null || _multiSelectedIds.Count > 1) return false;
        RowDrag drag;
        if (Nodes?.FirstOrDefault(n => n.SymbolId == symbolId) is { } table)
            drag = new(symbolId, table.TableId, ComputeTableRect(table), RowHeight, -1, table.Columns.Count,
                i => table.Columns[i].ColumnId, () => Nodes?.Contains(table) == true);
        else if (ShapeNodes?.FirstOrDefault(n => n.SymbolId == symbolId) is
            { Kind: DiagramSymbolKind.ConceptualEntity, EntityAttributeRows: { } rows } entity)
        {
            var prefs = DisplayPreferences ?? new DiagramDisplayPreferences();
            if (!prefs.ShowAttributeNames && !prefs.ShowAttributeCodes && !prefs.ShowKeys &&
                !prefs.ShowDataTypes && !prefs.ShowNullability) return false;
            drag = new(symbolId, entity.ModelObjectId, ComputeShapeRect(entity), EntityRowHeight, -1, rows.Count,
                i => rows[i].AttributeId, () => ShapeNodes?.Contains(entity) == true);
        }
        else return false;
        int index = drag.RowAt(point);
        if (drag.Count < 2 || index < 0) return false;
        _columnDrag = drag with { Index = index };
        _tableDragPoint = point;
        pointer.Capture(this);
        return true;
    }

    /// <summary>仅为允许重接的已选中概念关系计算路径，确保端点手柄紧贴避障后的可见端点。</summary>
    /// <param name="entities">当前渲染或命中时共用的前景遮挡矩形。</param>
    /// <returns>可重接的关系图符及其有序顶点。</returns>
    private IEnumerable<(CanvasGenericEdge Edge, List<Point> Path)> SelectedConceptualPaths(
        (double X, double Y, double W, double H)[] entities)
    {
        foreach (var edge in GenericEdges ?? [])
        {
            if (!edge.IsSelected || !edge.ErEndpoints.HasValue ||
                ShapeNodes?.Any(s => s.SymbolId == edge.SourceSymbolId && s.Kind == DiagramSymbolKind.ConceptualEntity) != true ||
                !TryGetSymbolRect(edge.SourceSymbolId, out var source) ||
                !TryGetSymbolRect(edge.TargetSymbolId, out var target)) continue;
            yield return (edge, GetGenericEdgePath(edge, source, target, DisplayPreferences, entities));
        }
    }

    private bool BeginEndpointDrag(Point point, IPointer pointer)
    {
        if (ReconnectCommand is null || (Edges?.Any(e => e.IsSelected) != true &&
            GenericEdges?.Any(e => e.IsSelected && e.ErEndpoints.HasValue) != true)) return false;
        var entities = EntityBounds(Nodes, ShapeNodes, Annotations);
        foreach (var edge in Edges ?? [])
        {
            if (!edge.IsSelected || !TryGetSymbolRect(edge.SourceSymbolId, out var source) ||
                !TryGetSymbolRect(edge.TargetSymbolId, out var target)) continue;
            var path = GetEdgePath(edge, source, target, edge.BendPoints, DisplayPreferences, entities);
            if (Begin(path, edge.SymbolId, edge.SourceSymbolId, edge.TargetSymbolId, false,
                () => Edges?.Contains(edge) == true)) return true;
        }
        foreach (var (edge, path) in SelectedConceptualPaths(entities))
            if (Begin(path, edge.SymbolId, edge.SourceSymbolId, edge.TargetSymbolId, true,
                () => GenericEdges?.Contains(edge) == true)) return true;
        return false;

        bool Begin(List<Point> path, string id, string sourceId, string targetId, bool conceptual, Func<bool> current)
        {
            if (path.Count < 2) return false;
            double start = double.Hypot(path[0].X - point.X, path[0].Y - point.Y);
            double end = double.Hypot(path[^1].X - point.X, path[^1].Y - point.Y);
            if (Math.Min(start, end) > 8 / DiagramViewport.NormalizeZoom(ZoomLevel)) return false;
            bool moveSource = start <= end;
            _endpointDrag = new(id, moveSource ? sourceId : targetId, moveSource ? targetId : sourceId,
                moveSource, moveSource ? path[^1] : path[0], conceptual, current);
            _tableDragPoint = point;
            pointer.Capture(this);
            return true;
        }
    }

    private bool CanDropEndpoint(EndpointDrag drag, string? hit) => hit != null && hit != drag.OriginalNode &&
        (drag.Conceptual ? hit != drag.FixedNode && ShapeNodes?.Any(n => n.SymbolId == hit && n.Kind == DiagramSymbolKind.ConceptualEntity) == true
            : Nodes?.Any(n => n.SymbolId == hit) == true);

    private void DrawEndpointHandles(DrawingContext context, List<Point> path)
    {
        if (path.Count < 2) return;
        double radius = 6 / DiagramViewport.NormalizeZoom(ZoomLevel);
        var pen = new Pen(Brushes.White, radius / 3);
        context.DrawEllipse(Brushes.DarkOrange, pen, path[0], radius, radius);
        context.DrawEllipse(Brushes.DarkOrange, pen, path[^1], radius, radius);
    }

    private void DrawTableDrag(DrawingContext context)
    {
        if (_columnDrag == null && _endpointDrag == null) return;
        var pen = new Pen(Brushes.DodgerBlue, 2);
        if (_columnDrag is { } drag && drag.RowAt(_tableDragPoint) is var index && index >= 0)
        {
            var rect = drag.Card;
            double y = rect.Y + HeaderHeight + 4 + (index > drag.Index ? index + 1 : index) * drag.Height;
            context.DrawLine(pen, new Point(rect.Left, y), new Point(rect.Right, y));
        }
        if (_endpointDrag is { } endpoint)
        {
            context.DrawLine(pen, endpoint.Fixed, _tableDragPoint);
            string? hit = HitTestTopmostSymbolOrAnnotation(_tableDragPoint);
            if (CanDropEndpoint(endpoint, hit) && TryGetSymbolRect(hit!, out var bounds))
                context.DrawRectangle(null, pen, bounds);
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
        if (column is { } drag && hit == drag.SymbolId && drag.IsCurrent())
        {
            int index = drag.RowAt(point);
            if (index >= 0 && index != drag.Index)
            {
                var request = new CanvasColumnMove(drag.OwnerId, drag.IdAt(drag.Index), drag.IdAt(index));
                if (MoveColumnCommand?.CanExecute(request) == true) MoveColumnCommand.Execute(request);
            }
        }
        if (endpoint is { } link && link.IsCurrent() && hit != null && CanDropEndpoint(link, hit))
        {
            var request = new CanvasReconnect(link.SymbolId, link.Source, hit);
            if (ReconnectCommand?.CanExecute(request) == true) ReconnectCommand.Execute(request);
        }
        return true;
    }
}
