using System.Globalization;
using System.Net;
using System.Text;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Application.Export;

/// <summary>
/// 跨平台独立矢量 SVG 图纸导出器，直接从领域模型与图纸符号生成标准 W3C SVG 1.1 矢量图，支持无限无损缩放与浏览器/Word 嵌入。
/// </summary>
public sealed partial class DiagramSvgExporter : IDiagramSvgExporter
{
    /// <summary>初始化矢量 SVG 图纸导出器。</summary>
    public DiagramSvgExporter()
    {
    }

    /// <summary>
    /// 将指定图纸导出为标准独立 SVG XML 字符串。
    /// </summary>
    /// <param name="document">多模型文档。</param>
    /// <param name="diagramId">图纸稳定标识。</param>
    /// <returns>格式化的 SVG XML 文本。</returns>
    public string ExportDiagramToSvg(ModelDocument document, string diagramId)
    {
        ArgumentNullException.ThrowIfNull(document);
        Diagram? diagram = document.FindDiagram(diagramId) ?? document.Diagrams.FirstOrDefault();
        if (diagram is null)
        {
            return "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"640\" height=\"360\"></svg>";
        }

        // 计算全局包围盒以便自适应 viewBox
        double minX = 0;
        double minY = 0;
        double maxX = 1100;
        double maxY = 640;

        Dictionary<string, (double X, double Y, double W, double H)> rects = new(StringComparer.Ordinal);
        Dictionary<string, (TableSymbol Symbol, int Columns)> tableBounds = new();
        DiagramPoint? DisplayAnchor(string id, DiagramPoint? point) =>
            tableBounds.TryGetValue(id, out var table) ? table.Symbol.DisplayAnchor(point, table.Columns) : point;
        foreach (TableSymbol s in diagram.TableSymbols)
        {
            int columns = document.FindTable(s.TableId)?.Columns.Count ?? 0;
            tableBounds[s.Id] = (s, columns);
            var size = TableSymbol.DisplaySize(s.Width, s.Height, columns);
            rects[s.Id] = (s.X, s.Y, size.Width, size.Height);
            ExpandBounds(ref minX, ref minY, ref maxX, ref maxY, s.X, s.Y, size.Width, size.Height);
        }

        foreach (DiagramNodeSymbol n in diagram.NodeSymbols)
        {
            rects[n.Id] = (n.X, n.Y, n.Width, n.Height);
            ExpandBounds(ref minX, ref minY, ref maxX, ref maxY, n.X, n.Y, n.Width, n.Height);
        }

        foreach (DiagramAnnotation a in diagram.Annotations)
        {
            rects[a.Id] = (a.X, a.Y, a.Width, a.Height);
            ExpandBounds(ref minX, ref minY, ref maxX, ref maxY, a.X, a.Y, a.Width, a.Height);
        }

        double width = Math.Ceiling(maxX - minX + 80);
        double height = Math.Ceiling(maxY - minY + 80);
        double vx = Math.Floor(minX - 40);
        double vy = Math.Floor(minY - 40);

        StringBuilder sb = new();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine(string.Format(
            CultureInfo.InvariantCulture,
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{0}\" height=\"{1}\" viewBox=\"{2} {3} {0} {1}\">",
            width, height, vx, vy));
        sb.AppendLine($"  <title>{Escape(diagram.Name)}</title>");
        if (diagram.Kind is DiagramKind.PhysicalEr or DiagramKind.LogicalEr or DiagramKind.ConceptualEr &&
            diagram.DisplayPreferences.RelationshipNotation == RelationshipNotation.CrowFoot)
            AddCrowFootMarkers(sb);
        sb.AppendLine("  <defs><marker id=\"arrow\" viewBox=\"0 0 10 10\" refX=\"9\" refY=\"5\" markerWidth=\"7\" markerHeight=\"7\" orient=\"auto-start-reverse\"><path d=\"M 0 0 L 10 5 L 0 10 z\" fill=\"#475569\"/></marker><marker id=\"inheritance-arrow\" viewBox=\"0 0 12 12\" refX=\"11\" refY=\"6\" markerWidth=\"9\" markerHeight=\"9\" orient=\"auto-start-reverse\"><path d=\"M 1 1 L 11 6 L 1 11 z\" fill=\"#FFFFFF\" stroke=\"#FA8C16\" stroke-width=\"1.4\"/></marker></defs>");
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <rect x=\"{0}\" y=\"{1}\" width=\"{2}\" height=\"{3}\" fill=\"#F8FAFC\" />", vx, vy, width, height));

        /// <summary>按照画布绘制顺序输出批注，包和分区底色必须位于关系线与实体后方。</summary>
        /// <param name="background">为真时绘制背景分组，为假时绘制其余前景图形。</param>
        void DrawAnnotations(bool background)
        {
            foreach (DiagramAnnotation a in diagram.Annotations)
            {
                bool isGroup = a.Kind is DiagramAnnotationKind.PackageBox or DiagramAnnotationKind.ArchitectureArea;
                if (isGroup != background || !rects.TryGetValue(a.Id, out var r)) continue;
                string fill = string.IsNullOrWhiteSpace(a.FillColor) ? "#FFFBE6" : a.FillColor;
                if (!isGroup && !ErObstacles.IsFilledForeground(a.Kind, a.FillColor)) fill = "none";
                string stroke = string.IsNullOrWhiteSpace(a.StrokeColor) ? "#FAAD14" : a.StrokeColor;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <rect x=\"{0:0.#}\" y=\"{1:0.#}\" width=\"{2:0.#}\" height=\"{3:0.#}\" rx=\"4\" fill=\"{4}\" stroke=\"{5}\" stroke-width=\"1.4\" />", r.X, r.Y, r.W, r.H, Escape(fill), Escape(stroke)));
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.#}\" y=\"{1:0.#}\" font-family=\"Segoe UI, sans-serif\" font-size=\"11.5\" font-weight=\"bold\" fill=\"#1F2937\">{2}</text>", r.X + 8, r.Y + 20, Escape(a.Title)));
            }
        }

        DrawAnnotations(background: true);

        // 1. 绘制外键与通用连线
        var parallelLanes = ErRelationshipPath.ParallelLanes(diagram);
        var entities = ErObstacles.FromDiagram(diagram, table => rects[table.Id]);
        foreach (ForeignKeySymbol fkSym in diagram.ForeignKeySymbols)
        {
            if (rects.TryGetValue(fkSym.SourceTableSymbolId, out var sr) && rects.TryGetValue(fkSym.TargetTableSymbolId, out var tr))
            {
                ForeignKey? fk = document.FindForeignKey(fkSym.ForeignKeyId);
                if (diagram.Kind == DiagramKind.PhysicalEr && ErCardinality.Resolve(document, diagram, fkSym) is { } ends)
                {
                    AddErLine(sb, diagram.DisplayPreferences, ends, fkSym.ShowLabel ? fk?.ConstraintName ?? "" : "",
                        fkSym.SourceTableSymbolId == fkSym.TargetTableSymbolId, sr, tr, fkSym.BendPoints,
                        DisplayAnchor(fkSym.SourceTableSymbolId, fkSym.SourceAnchor), DisplayAnchor(fkSym.TargetTableSymbolId, fkSym.TargetAnchor),
                        parallelLanes.GetValueOrDefault(fkSym.Id), entities);
                    continue;
                }
                string pts = BuildPolylinePoints(sr, tr, fkSym.BendPoints);
                sb.AppendLine($"  <polyline points=\"{pts}\" fill=\"none\" stroke=\"#1677FF\" stroke-width=\"1.6\" marker-end=\"url(#arrow)\" />");
                if (fk is not null)
                {
                    double mx = (sr.X + sr.W / 2 + tr.X + tr.W / 2) / 2;
                    double my = (sr.Y + sr.H / 2 + tr.Y + tr.H / 2) / 2 - 4;
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.#}\" y=\"{1:0.#}\" font-family=\"Segoe UI, sans-serif\" font-size=\"10.5\" fill=\"#334155\" text-anchor=\"middle\">{2}</text>", mx, my, Escape(fk.ConstraintName)));
                }
            }
        }

        foreach (DiagramEdgeSymbol edge in diagram.EdgeSymbols)
        {
            if (rects.TryGetValue(edge.SourceNodeSymbolId, out var sr) && rects.TryGetValue(edge.TargetNodeSymbolId, out var tr))
            {
                if (diagram.Kind is DiagramKind.ConceptualEr or DiagramKind.LogicalEr && ErCardinality.Resolve(document, diagram, edge) is { } ends)
                {
                    AddErLine(sb, diagram.DisplayPreferences, ends, edge.Label, edge.SourceNodeSymbolId == edge.TargetNodeSymbolId,
                        sr, tr, edge.BendPoints, edge.SourceAnchor, edge.TargetAnchor, parallelLanes.GetValueOrDefault(edge.Id), entities);
                    continue;
                }
                if (ErRelationshipPath.IsErInheritance(diagram, edge))
                {
                    AddErInheritanceLine(sb, diagram.DisplayPreferences, edge.StyleKind == "Inheritance", edge.Label,
                        edge.SourceNodeSymbolId == edge.TargetNodeSymbolId, sr, tr, edge.BendPoints, edge.SourceAnchor,
                        edge.TargetAnchor, parallelLanes.GetValueOrDefault(edge.Id), entities);
                    continue;
                }
                string pts = BuildPolylinePoints(sr, tr, []);
                sb.AppendLine($"  <polyline points=\"{pts}\" fill=\"none\" stroke=\"#475569\" stroke-width=\"1.5\" marker-end=\"url(#arrow)\" />");
                if (!string.IsNullOrWhiteSpace(edge.Label))
                {
                    double mx = (sr.X + sr.W / 2 + tr.X + tr.W / 2) / 2;
                    double my = (sr.Y + sr.H / 2 + tr.Y + tr.H / 2) / 2 - 4;
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.#}\" y=\"{1:0.#}\" font-family=\"Segoe UI, sans-serif\" font-size=\"10.5\" fill=\"#334155\" text-anchor=\"middle\">{2}</text>", mx, my, Escape(edge.Label)));
                }
            }
        }

        foreach (NoteLinkSymbol link in diagram.NoteLinks)
        {
            if (rects.TryGetValue(link.SourceId, out var sr) && rects.TryGetValue(link.TargetId, out var tr))
            {
                sb.AppendLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "  <line x1=\"{0:0.#}\" y1=\"{1:0.#}\" x2=\"{2:0.#}\" y2=\"{3:0.#}\" stroke=\"#D48806\" stroke-width=\"1.4\" stroke-dasharray=\"5,4\" />",
                    sr.X + sr.W / 2, sr.Y + sr.H / 2, tr.X + tr.W / 2, tr.Y + tr.H / 2));
            }
        }

        // 2. 绘制物理表矢量卡片
        foreach (TableSymbol sym in diagram.TableSymbols)
        {
            Table? table = document.FindTable(sym.TableId);
            if (table is null || !rects.TryGetValue(sym.Id, out var r)) continue;

            string accent = string.IsNullOrWhiteSpace(sym.AccentColor) ? "#1677FF" : sym.AccentColor;
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <rect x=\"{0:0.#}\" y=\"{1:0.#}\" width=\"{2:0.#}\" height=\"{3:0.#}\" rx=\"8\" fill=\"#FFFFFF\" stroke=\"#CBD5E1\" stroke-width=\"1.2\" />", r.X, r.Y, r.W, r.H));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <rect x=\"{0:0.#}\" y=\"{1:0.#}\" width=\"{2:0.#}\" height=\"4\" rx=\"2\" fill=\"{3}\" />", r.X, r.Y, r.W, Escape(accent)));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.#}\" y=\"{1:0.#}\" font-family=\"Segoe UI, sans-serif\" font-size=\"12.5\" font-weight=\"bold\" fill=\"#0F172A\">{2}</text>", r.X + 10, r.Y + 22, Escape(table.DisplayName)));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.#}\" y=\"{1:0.#}\" font-family=\"Segoe UI, sans-serif\" font-size=\"10.5\" fill=\"#64748B\">{2}</text>", r.X + 10, r.Y + 37, Escape(table.GetQualifiedCode())));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <line x1=\"{0:0.#}\" y1=\"{1:0.#}\" x2=\"{2:0.#}\" y2=\"{1:0.#}\" stroke=\"#E2E8F0\" />", r.X, r.Y + 44, r.X + r.W));

            double rowY = r.Y + 62;
            foreach (Column col in table.Columns)
            {
                string pk = table.IsPrimaryKeyColumn(col.Id) ? "[PK] " : string.Empty;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.#}\" y=\"{1:0.#}\" font-family=\"Consolas, monospace\" font-size=\"11\" fill=\"#1E293B\">{2}{3}</text>", r.X + 10, rowY, pk, Escape(col.Code)));
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.#}\" y=\"{1:0.#}\" font-family=\"Consolas, monospace\" font-size=\"10.5\" fill=\"#64748B\" text-anchor=\"end\">{2}</text>", r.X + r.W - 10, rowY, Escape(col.LogicalType.ToString())));
                rowY += 22;
            }
        }

        // 3. 绘制通用模型节点与自由批注
        foreach (DiagramNodeSymbol n in diagram.NodeSymbols)
        {
            if (!rects.TryGetValue(n.Id, out var r)) continue;
            string accent = string.IsNullOrWhiteSpace(n.AccentColor) ? "#722ED1" : n.AccentColor;
            string label = ResolveNodeTitle(document, n);
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <rect x=\"{0:0.#}\" y=\"{1:0.#}\" width=\"{2:0.#}\" height=\"{3:0.#}\" rx=\"8\" fill=\"#FFFFFF\" stroke=\"{4}\" stroke-width=\"1.6\" />", r.X, r.Y, r.W, r.H, Escape(accent)));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.#}\" y=\"{1:0.#}\" font-family=\"Segoe UI, sans-serif\" font-size=\"12\" font-weight=\"bold\" fill=\"#0F172A\" text-anchor=\"middle\">{2}</text>", r.X + r.W / 2, r.Y + r.H / 2 + 4, Escape(label)));
        }

        DrawAnnotations(background: false);

        sb.AppendLine("</svg>");
        return sb.ToString();
    }

    /// <summary>生成 SVG 折线顶点列表。</summary>
    private static string BuildPolylinePoints((double X, double Y, double W, double H) sr, (double X, double Y, double W, double H) tr, IReadOnlyList<DiagramPoint> bends)
    {
        List<string> pts = [string.Format(CultureInfo.InvariantCulture, "{0:0.#},{1:0.#}", sr.X + sr.W / 2, sr.Y + sr.H / 2)];
        foreach (DiagramPoint bp in bends)
        {
            pts.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.#},{1:0.#}", bp.X, bp.Y));
        }

        pts.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.#},{1:0.#}", tr.X + tr.W / 2, tr.Y + tr.H / 2));
        return string.Join(" ", pts);
    }

    /// <summary>按节点关联对象解析显示名称。</summary>
    private static string ResolveNodeTitle(ModelDocument doc, DiagramNodeSymbol sym)
    {
        return doc.FindConceptualEntity(sym.ModelObjectId)?.DisplayName
            ?? doc.FindLogicalEntity(sym.ModelObjectId)?.DisplayName
            ?? doc.FindBpmNode(sym.ModelObjectId)?.Name
            ?? doc.FindOomClassifier(sym.ModelObjectId)?.Name
            ?? doc.XsmItems.FirstOrDefault(x => x.Id == sym.ModelObjectId)?.Name
            ?? doc.EamNodes.FirstOrDefault(e => e.Id == sym.ModelObjectId)?.Name
            ?? doc.DmmNodes.FirstOrDefault(d => d.Id == sym.ModelObjectId)?.Name
            ?? sym.Kind.ToString();
    }

    /// <summary>扩展 SVG 外包矩形边界。</summary>
    private static void ExpandBounds(ref double minX, ref double minY, ref double maxX, ref double maxY, double x, double y, double w, double h)
    {
        if (x < minX) minX = x;
        if (y < minY) minY = y;
        if (x + w > maxX) maxX = x + w;
        if (y + h > maxY) maxY = y + h;
    }

    /// <summary>对 XML 文本进行安全转义。</summary>
    private static string Escape(string? raw) => WebUtility.HtmlEncode(raw ?? string.Empty);
}
