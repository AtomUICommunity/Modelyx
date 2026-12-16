using System.Globalization;
using System.Text;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Shared;

namespace Modeling.Application.Export;

public sealed partial class DiagramSvgExporter
{
    /// <summary>生成四种端点标记。标记的原点是实体边框，圆、杠或三叉均向连线内侧延伸。</summary>
    private static void AddCrowFootMarkers(StringBuilder svg)
    {
        svg.AppendLine("<defs>");
        foreach (var cardinality in Enum.GetValues<CardinalityKind>())
        {
            svg.AppendLine($"<marker id=\"er-{cardinality}\" refX=\"0\" refY=\"0\" markerWidth=\"24\" markerHeight=\"14\" viewBox=\"-22 -7 24 14\" markerUnits=\"userSpaceOnUse\" orient=\"auto-start-reverse\">");
            var maxMark = cardinality is CardinalityKind.ZeroOrMany or CardinalityKind.OneOrMany
                ? "M 0,-5 L -11,0 L 0,5" : "M -6,-5 V 5";
            svg.AppendLine($"<path d=\"{maxMark}\" fill=\"none\" stroke=\"#008c95\"/>");
            svg.AppendLine(cardinality is CardinalityKind.ZeroOrOne or CardinalityKind.ZeroOrMany
                ? "<circle cx=\"-16\" cy=\"0\" r=\"3.2\" stroke=\"#008c95\" fill=\"white\"/>"
                : "<path d=\"M -15,-5 V 5\" stroke=\"#008c95\"/>");
            svg.AppendLine("</marker>");
        }
        svg.AppendLine("</defs>");
    }

    /// <summary>导出 ER 关系的可见端点、走线和关系名称，并为自引用保留外部环路。</summary>
    private static void AddErLine(StringBuilder svg, DiagramDisplayPreferences preferences,
        (CardinalityKind Source, CardinalityKind Target) ends, string label, bool self,
        (double X, double Y, double W, double H) source, (double X, double Y, double W, double H) target,
        IReadOnlyList<DiagramPoint> bends, DiagramPoint? startAnchor, DiagramPoint? endAnchor)
    {
        bool direct = preferences.LineRoutingStyle == "Direct";
        var path = new List<DiagramPoint>();
        var from = new DiagramPoint(source.X + source.W / 2, source.Y + source.H / 2);
        var to = new DiagramPoint(target.X + target.W / 2, target.Y + target.H / 2);
        if (self && (direct || bends.Count == 0))
        {
            double right = source.X + source.W;
            double top = source.Y + source.H / 3, bottom = source.Y + 2 * source.H / 3;
            path.AddRange([new(right, top), new(right + 32, top), new(right + 32, bottom), new(right, bottom)]);
        }
        else if (!direct && (bends.Count > 0 || startAnchor != null || endAnchor != null))
        {
            path.AddRange(ManualRelationshipPath.Visible(source, target, bends, startAnchor, endAnchor));
        }
        else if (direct)
        {
            path.Add(ClipToBorder(from, to, source.W, source.H));
            path.Add(ClipToBorder(to, from, target.W, target.H));
        }
        else if (Math.Abs(from.X - to.X) >= Math.Abs(from.Y - to.Y))
        {
            var start = new DiagramPoint(from.X + Math.Sign(to.X - from.X) * source.W / 2, from.Y);
            var end = new DiagramPoint(to.X - Math.Sign(to.X - from.X) * target.W / 2, to.Y);
            double x = (start.X + end.X) / 2;
            path.AddRange([start, new(x,start.Y), new(x,end.Y), end]);
        }
        else
        {
            var start = new DiagramPoint(from.X, from.Y + Math.Sign(to.Y - from.Y) * source.H / 2);
            var end = new DiagramPoint(to.X, to.Y - Math.Sign(to.Y - from.Y) * target.H / 2);
            double y = (start.Y + end.Y) / 2;
            path.AddRange([start, new(start.X,y), new(end.X,y), end]);
        }

        string points = string.Join(" ", path.Select(p => FormattableString.Invariant($"{p.X:0.##},{p.Y:0.##}")));
        bool crow = preferences.RelationshipNotation == RelationshipNotation.CrowFoot;
        string markers = crow ? $"marker-start=\"url(#er-{ends.Source})\" marker-end=\"url(#er-{ends.Target})\"" : "marker-end=\"url(#arrow)\"";
        svg.AppendLine($"<polyline points=\"{points}\" fill=\"none\" stroke=\"{(crow ? "#008c95" : "#475569")}\" stroke-width=\"{(crow ? "1" : "1.6")}\" {markers}/>");
        if (label.Length == 0) return;
        var segment = path.Zip(path.Skip(1), (a, b) => (a, b)).MaxBy(s => Math.Pow(s.a.X - s.b.X, 2) + Math.Pow(s.a.Y - s.b.Y, 2));
        double labelX = (segment.a.X + segment.b.X) / 2;
        double labelY = (segment.a.Y + segment.b.Y) / 2;
        double dx = Math.Abs(segment.b.X - segment.a.X), dy = Math.Abs(segment.b.Y - segment.a.Y);
        bool beside = dy > dx;
        // 保持关系名水平。在斜线经过文字左右两端的范围内预留距离，陡线则让整段文字位于右侧。
        if (beside)
        {
            labelX += 4 + dx / dy * 7;
            labelY += 3;
        }
        else
        {
            double width = label.EnumerateRunes().Sum(r => r.IsAscii ? 7.2 : 11.0);
            labelY -= 4 + (dx > 0 ? dy / dx * width / 2 : 0);
        }
        svg.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "<text x=\"{0:0.##}\" y=\"{1:0.##}\" text-anchor=\"{2}\" font-family=\"sans-serif\" font-size=\"10.5\" fill=\"#334155\">{3}</text>",
            labelX, labelY, beside ? "start" : "middle", Escape(label)));
    }

    /// <summary>将中心连线裁剪到矩形边框，避免端点符号被稍后绘制的不透明实体遮住。</summary>
    private static DiagramPoint ClipToBorder(DiagramPoint center, DiagramPoint toward, double width, double height)
    {
        double dx = toward.X - center.X, dy = toward.Y - center.Y;
        if (dx == 0 && dy == 0) return center;
        double scale = Math.Max(Math.Abs(dx) / Math.Max(.5, width / 2), Math.Abs(dy) / Math.Max(.5, height / 2));
        return new DiagramPoint(center.X + dx / scale, center.Y + dy / scale);
    }
}
