using Avalonia;
using Avalonia.Media;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.Canvas;

public sealed partial class DiagramCanvasControl
{
    /// <summary>直线投影不改写保存的锚点及折点，自引用即使在直线模式也绕开实体。</summary>
    private static List<Point> GetErPath(Rect source, Rect target, string sourceId, string targetId,
        IReadOnlyList<DiagramPoint> bends, DiagramPoint? sourceAnchor, DiagramPoint? targetAnchor, DiagramDisplayPreferences? preferences)
    {
        if (preferences?.LineRoutingStyle == "Direct" && sourceId != targetId)
            return [BorderToward(source, target.Center), BorderToward(target, source.Center)];
        if ((sourceId == targetId && preferences?.LineRoutingStyle == "Direct") ||
            (bends.Count == 0 && sourceAnchor == null && targetAnchor == null))
            return ComputeOrthogonalPath(source, target, sourceId, targetId);

        return ManualRelationshipPath.Visible((source.X, source.Y, source.Width, source.Height),
            (target.X, target.Y, target.Width, target.Height), bends, sourceAnchor, targetAnchor)
            .Select(p => new Point(p.X, p.Y)).ToList();
    }

    /// <summary>取两实体中心连线与本矩形的交点，支持水平、垂直和倾斜方向。</summary>
    private static Point BorderToward(Rect rect, Point target)
    {
        var delta = target - rect.Center;
        double lengthFactor = Math.Max(Math.Abs(delta.X) / Math.Max(.5, rect.Width / 2), Math.Abs(delta.Y) / Math.Max(.5, rect.Height / 2));
        return lengthFactor == 0 ? rect.Center : rect.Center + delta / lengthFactor;
    }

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
}
