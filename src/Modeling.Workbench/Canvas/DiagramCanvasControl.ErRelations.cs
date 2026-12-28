using Avalonia;
using Avalonia.Media;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.Canvas;

public sealed partial class DiagramCanvasControl
{
    /// <summary>按当前帧的实际位置和尺寸收集遮挡区域，整张图的关系线和手柄复用同一份快照。</summary>
    /// <param name="tables">按列数撑开高度的物理表。</param>
    /// <param name="shapes">画布或打印快照中的通用图元。</param>
    /// <param name="annotations">画布前景批注，打印快照不绘制批注时留空。</param>
    /// <param name="selectedOnly">仅打印选择区域时，不为未输出的节点绕路。</param>
    /// <returns>图纸逻辑坐标下的卡片和批注矩形，包含拖动或调整尺寸中的临时位置。</returns>
    private static (double X, double Y, double W, double H)[] EntityBounds(IReadOnlyList<CanvasTableNode>? tables,
        IReadOnlyList<CanvasShapeNode>? shapes, IReadOnlyList<CanvasAnnotationItem>? annotations = null, bool selectedOnly = false) =>
        (tables ?? []).Where(t => !selectedOnly || t.IsSelected).Select(ComputeTableRect)
            .Concat((shapes ?? []).Where(s => (!selectedOnly || s.IsSelected) && ErObstacles.IsCard(s.Kind)).Select(ComputeShapeRect))
            .Concat((annotations ?? []).Where(a => ErObstacles.IsFilledForeground(a.Kind, a.FillColor)).Select(ComputeAnnotationRect))
            .Select(r => (r.X, r.Y, r.Width, r.Height)).ToArray();

    /// <summary>将共享的 ER 走线投影到画布，拖动预览、端点手柄和线条命中共用同一组顶点。</summary>
    /// <param name="source">源图符当前显示边界。</param>
    /// <param name="target">目标图符当前显示边界。</param>
    /// <param name="self">是否连接同一图符。</param>
    /// <param name="bends">已提交或拖动预览中的折点。</param>
    /// <param name="sourceAnchor">原生起点锚点，可为空。</param>
    /// <param name="targetAnchor">原生终点锚点，可为空。</param>
    /// <param name="preferences">当前图纸的走线设置，缺省使用正交模式。</param>
    /// <param name="lane">同一对图符的平行线位置。</param>
    /// <param name="insertIndices">命中绿色控点时接收可见段到手工折点下标的映射。</param>
    /// <param name="entities">同一张图中需要避让的实体范围。</param>
    /// <returns>按关系方向排列的画布逻辑坐标。</returns>
    private static List<Point> GetErPath(Rect source, Rect target, bool self, IReadOnlyList<DiagramPoint> bends,
        DiagramPoint? sourceAnchor, DiagramPoint? targetAnchor, DiagramDisplayPreferences? preferences, (int Index, int Count) lane,
        List<int>? insertIndices = null, (double X, double Y, double W, double H)[]? entities = null) =>
        ErRelationshipPath.Visible((source.X, source.Y, source.Width, source.Height),
            (target.X, target.Y, target.Width, target.Height), self, preferences?.LineRoutingStyle == "Direct",
            bends, sourceAnchor, targetAnchor, lane, insertIndices, entities).ConvertAll(p => new Point(p.X, p.Y));

    /// <summary>信息工程记法使用细线和无底色的关系名。起终点分别使用自己的基数和局部路径方向。</summary>
    private static void DrawCrowFootRelation(DrawingContext context, List<Point> path,
        (CardinalityKind Source, CardinalityKind Target) ends, string label, bool dark, bool highlighted, bool monochrome)
    {
        var color = monochrome ? Colors.Black : highlighted ? Color.Parse("#1677FF") : dark ? Color.Parse("#5CDADB") : Color.Parse("#008C95");
        var pen = new Pen(new SolidColorBrush(color), highlighted ? 1.8 : 1);
        for (int i = 1; i < path.Count; i++) context.DrawLine(pen, path[i - 1], path[i]);
        IBrush fill = dark ? new SolidColorBrush(Color.Parse("#14171F")) : Brushes.White;
        DrawCardinality(context, path, true, ends.Source, pen, fill);
        DrawCardinality(context, path, false, ends.Target, pen, fill);
        if (string.IsNullOrWhiteSpace(label)) return;
        var (text, origin) = RelationLabel(path, label, dark ? Brushes.WhiteSmoke : Brushes.Black);
        context.DrawText(text, origin);
    }

    /// <summary>由实体边往外依次绘制最大与最小基数；圆表示零，竖杠表示一，三叉表示多。</summary>
    private static void DrawCardinality(DrawingContext context, List<Point> path, bool start, CardinalityKind value, IPen pen, IBrush fill)
    {
        Point tip = start ? path[0] : path[^1];
        int step = start ? 1 : -1;
        for (int i = start ? 1 : path.Count - 2; i >= 0 && i < path.Count; i += step)
        {
            var delta = path[i] - tip;
            double length = double.Hypot(delta.X, delta.Y);
            if (length < .001) continue;
            var unit = delta / length;
            // 两个标记共用一小段直线时同步缩短，避免圆跨过对端。
            double scale = Math.Min(1, length / (path.Count == 2 ? 40 : 20));
            var axis = unit * scale;
            var normal = new Vector(-unit.Y, unit.X) * scale;
            void Bar(double distance)
            {
                var at = tip + axis * distance;
                context.DrawLine(pen, at + normal * 5, at - normal * 5);
            }
            if (value is CardinalityKind.ZeroOrMany or CardinalityKind.OneOrMany)
            {
                var hub = tip + axis * 11;
                context.DrawLine(pen, tip + normal * 5, hub);
                context.DrawLine(pen, tip - normal * 5, hub);
            }
            else Bar(6);
            if (value is CardinalityKind.ZeroOrOne or CardinalityKind.ZeroOrMany)
                context.DrawEllipse(fill, pen, tip + axis * 16, 3.2 * scale, 3.2 * scale);
            else Bar(15);
            return;
        }
    }

    /// <summary>找出最长一段，在横向或斜向线段上方、竖向线段右侧排关系名称。</summary>
    private static (FormattedText Text, Point Origin) RelationLabel(List<Point> path, string label, IBrush ink)
    {
        int best = 1;
        double longest = 0;
        for (int i = 1; i < path.Count; i++)
        {
            var segment = path[i] - path[i - 1];
            double length = segment.X * segment.X + segment.Y * segment.Y;
            if (length > longest) { longest = length; best = i; }
        }
        var a = path[best - 1];
        var b = path[best];
        var text = CreateText(label, 10.5, FontWeight.Normal, ink, 1600);
        return (text, RelationLabelOrigin(a, b, new Size(text.Width, text.Height)));
    }

    /// <summary>在斜线上方或右方放置完整文字矩形，给最靠近线条的文字角留出间隔。</summary>
    private static Point RelationLabelOrigin(Point a, Point b, Size size)
    {
        var midpoint = a + (b - a) / 2;
        double dx = Math.Abs(b.X - a.X), dy = Math.Abs(b.Y - a.Y);
        if (dy > 2 * dx)
            return new Point(midpoint.X + 4 + dx / dy * size.Height / 2, midpoint.Y - size.Height / 2);
        double rise = dx > 0 ? dy / dx * size.Width / 2 : 0;
        return new Point(midpoint.X - size.Width / 2, midpoint.Y - size.Height - 2 - rise);
    }

    /// <summary>标签与线条均可用来打开关系属性，点击范围与实际显示的文字一致。</summary>
    private static bool HitRelationLabel(List<Point> path, string label, Point pointer)
    {
        if (path.Count < 2 || string.IsNullOrWhiteSpace(label)) return false;
        var (text, origin) = RelationLabel(path, label, Brushes.Black);
        return new Rect(origin, new Size(text.Width, text.Height)).Inflate(2).Contains(pointer);
    }

    /// <summary>将落在 ISA 继承枢纽外接矩形边框上的端点沿连线方向贴合到三角形实际斜边，消除水平/顶侧接入时的视觉空隙。</summary>
    /// <param name="hub">ISA 继承枢纽的外接矩形，三角形顶点位于顶边中点、底边与矩形底边重合。</param>
    /// <param name="endpoint">ER 正交路由算出的外接矩形边框端点。</param>
    /// <param name="neighbor">与该端点相邻的下一个路径顶点，用于保持原有水平、垂直或斜向方向不变。</param>
    /// <returns>贴合到三角形轮廓上的端点坐标。</returns>
    private static Point SnapToInheritanceHub(Rect hub, Point endpoint, Point neighbor)
    {
        double halfWidth = hub.Width / 2;
        if (halfWidth <= 0 || hub.Height <= 0) return endpoint;
        double cx = hub.X + halfWidth;

        // 水平接入左右边时沿原高度向内推至左右斜边，保持严格水平。
        if (Math.Abs(endpoint.Y - neighbor.Y) < 1e-6 && endpoint.Y >= hub.Top && endpoint.Y <= hub.Bottom)
        {
            double halfSpan = Math.Clamp((endpoint.Y - hub.Top) / hub.Height, 0, 1) * halfWidth;
            if (Math.Abs(endpoint.X - hub.Left) < 1e-3) return new Point(cx - halfSpan, endpoint.Y);
            if (Math.Abs(endpoint.X - hub.Right) < 1e-3) return new Point(cx + halfSpan, endpoint.Y);
            return endpoint;
        }

        // 竖直接入顶边时向下落到斜边，中心对齐时精确落在顶角；底边已与三角形重合无需调整。
        if (Math.Abs(endpoint.X - neighbor.X) < 1e-6 && endpoint.X >= hub.Left && endpoint.X <= hub.Right)
        {
            if (Math.Abs(endpoint.Y - hub.Top) < 1e-3)
            {
                double y = hub.Top + Math.Clamp(Math.Abs(endpoint.X - cx) / halfWidth, 0, 1) * hub.Height;
                return new Point(endpoint.X, y);
            }
            return endpoint;
        }

        // 直线模式等斜向接入时，取从相邻点指向三角形中心的线段与三角形三边的最近交点。
        Point apex = new(cx, hub.Top);
        Point bottomLeft = new(hub.Left, hub.Bottom);
        Point bottomRight = new(hub.Right, hub.Bottom);
        Point center = hub.Center;
        double bestT = double.PositiveInfinity;
        Point best = endpoint;
        CheckSide(apex, bottomLeft);
        CheckSide(apex, bottomRight);
        CheckSide(bottomLeft, bottomRight);
        return best;

        /// <summary>计算外侧点到三角形中心线段与指定三角形边的交点，保留最靠近外侧的一处。</summary>
        /// <param name="a">三角形边起点。</param>
        /// <param name="b">三角形边终点。</param>
        void CheckSide(Point a, Point b)
        {
            double rdx = center.X - neighbor.X, rdy = center.Y - neighbor.Y;
            double sdx = b.X - a.X, sdy = b.Y - a.Y;
            double denom = rdx * sdy - rdy * sdx;
            if (Math.Abs(denom) < 1e-9) return;
            double qpx = a.X - neighbor.X, qpy = a.Y - neighbor.Y;
            double t = (qpx * sdy - qpy * sdx) / denom;
            double u = (qpx * rdy - qpy * rdx) / denom;
            if (t >= 0 && t <= 1 && u >= 0 && u <= 1 && t < bestT)
            {
                bestT = t;
                best = new Point(neighbor.X + t * rdx, neighbor.Y + t * rdy);
            }
        }
    }
}
