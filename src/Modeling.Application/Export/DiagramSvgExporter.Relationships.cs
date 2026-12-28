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
    /// <param name="svg">追加关系图形和标签的 SVG 内容。</param>
    /// <param name="preferences">图纸的走线及基数记法设置。</param>
    /// <param name="ends">按图符方向排列的两端基数。</param>
    /// <param name="label">显示在线段旁的关系名称，空串表示隐藏。</param>
    /// <param name="self">两端是否属于同一个图符。</param>
    /// <param name="source">起点可见矩形。</param>
    /// <param name="target">终点可见矩形。</param>
    /// <param name="bends">原生中间折点序列。</param>
    /// <param name="startAnchor">映射到可见边界的起点锚点，可为空。</param>
    /// <param name="endAnchor">映射到可见边界的终点锚点，可为空。</param>
    /// <param name="lane">同一对图符之间的布线序号和总数。</param>
    /// <param name="entities">图中实体、物理表和前景批注的矩形，供走线避让使用。</param>
    private static void AddErLine(StringBuilder svg, DiagramDisplayPreferences preferences,
        (CardinalityKind Source, CardinalityKind Target) ends, string label, bool self,
        (double X, double Y, double W, double H) source, (double X, double Y, double W, double H) target,
        IReadOnlyList<DiagramPoint> bends, DiagramPoint? startAnchor, DiagramPoint? endAnchor, (int Index, int Count) lane,
        (double X, double Y, double W, double H)[] entities)
    {
        var path = ErRelationshipPath.Visible(source, target, self, preferences.LineRoutingStyle == "Direct",
            bends, startAnchor, endAnchor, lane, entities: entities);

        string points = string.Join(" ", path.Select(p => FormattableString.Invariant($"{p.X:0.##},{p.Y:0.##}")));
        bool crow = preferences.RelationshipNotation == RelationshipNotation.CrowFoot;
        string markers = crow ? $"marker-start=\"url(#er-{ends.Source})\" marker-end=\"url(#er-{ends.Target})\"" : "marker-end=\"url(#arrow)\"";
        svg.AppendLine($"<polyline points=\"{points}\" fill=\"none\" stroke=\"{(crow ? "#008c95" : "#475569")}\" stroke-width=\"{(crow ? "1" : "1.6")}\" {markers}/>");
        AppendErEdgeLabel(svg, path, label);
    }

    /// <summary>导出概念或逻辑 ER 继承连线，与普通关系共用正交规整和障碍避让路径。</summary>
    /// <param name="svg">追加继承线条和标签的 SVG 内容。</param>
    /// <param name="preferences">图纸的走线设置，支持正交与直线切换。</param>
    /// <param name="hasArrow">指向父实体的继承主线为真，子实体连向 ISA 的分支为假。</param>
    /// <param name="label">显示在线段旁的继承名称，空串表示不输出。</param>
    /// <param name="self">两端是否属于同一个图符。</param>
    /// <param name="source">起点可见矩形。</param>
    /// <param name="target">终点可见矩形。</param>
    /// <param name="bends">原生中间折点序列。</param>
    /// <param name="startAnchor">映射到可见边界的起点锚点，可为空。</param>
    /// <param name="endAnchor">映射到可见边界的终点锚点，可为空。</param>
    /// <param name="lane">同一对图符之间的布线序号和总数。</param>
    /// <param name="entities">图中实体、物理表和前景批注的矩形，供走线避让使用。</param>
    private static void AddErInheritanceLine(StringBuilder svg, DiagramDisplayPreferences preferences,
        bool hasArrow, string label, bool self,
        (double X, double Y, double W, double H) source, (double X, double Y, double W, double H) target,
        IReadOnlyList<DiagramPoint> bends, DiagramPoint? startAnchor, DiagramPoint? endAnchor, (int Index, int Count) lane,
        (double X, double Y, double W, double H)[] entities)
    {
        var path = ErRelationshipPath.Visible(source, target, self, preferences.LineRoutingStyle == "Direct",
            bends, startAnchor, endAnchor, lane, entities: entities);
        string points = string.Join(" ", path.Select(p => FormattableString.Invariant($"{p.X:0.##},{p.Y:0.##}")));
        string marker = hasArrow ? " marker-end=\"url(#inheritance-arrow)\"" : string.Empty;
        svg.AppendLine($"<polyline points=\"{points}\" fill=\"none\" stroke=\"#FA8C16\" stroke-width=\"1.6\"{marker}/>");
        AppendErEdgeLabel(svg, path, label);
    }

    /// <summary>在最长可见线段旁输出水平标签，竖向线段放在右侧、横向或斜向线段放在上方。</summary>
    /// <param name="svg">追加文字节点的 SVG 内容。</param>
    /// <param name="path">已经完成正交规整和避让的可见顶点序列。</param>
    /// <param name="label">待输出的连线名称，空串时跳过。</param>
    private static void AppendErEdgeLabel(StringBuilder svg, List<DiagramPoint> path, string label)
    {
        if (string.IsNullOrWhiteSpace(label) || path.Count < 2) return;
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
}
