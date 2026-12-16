using System.Globalization;
using System.Xml.Linq;
using Modeling.Domain.Diagrams;
using Modeling.ModelXml.Parsing;

namespace Modeling.ModelXml.Export;

internal sealed partial class BehaviorModelXmlWriter
{
    /// <summary>图纸引用实际业务对象。连线另以图纸内的图符为端点，同一对象可以在不同图纸使用不同位置。</summary>
    private void WriteDiagrams()
    {
        var diagrams = _document.Diagrams.Where(d => _bpm
            ? d.Kind == DiagramKind.BusinessProcess
            : d.Kind is DiagramKind.UmlClass or DiagramKind.UmlUseCase or DiagramKind.UmlSequence
                or DiagramKind.UmlActivity or DiagramKind.UmlStatechart or DiagramKind.UmlComponent or DiagramKind.UmlDeployment);
        var explicitParticipants = _document.Diagrams.SelectMany(d=>d.NodeSymbols)
            .Where(s=>s.Kind==DiagramSymbolKind.BpmParticipant).Select(s=>s.ModelObjectId).ToHashSet(StringComparer.Ordinal);
        foreach (var diagram in diagrams)
        {
            string tag = _bpm
                ? diagram.BpmDiagramType is "ChoreographyDiagram" or "ConversationDiagram" or "ProcessServiceDiagram" ? diagram.BpmDiagramType : "BusinessProcessDiagram"
                : diagram.Kind switch
                {
                    DiagramKind.UmlUseCase => "UseCaseDiagram",
                    DiagramKind.UmlSequence => "SequenceDiagram",
                    DiagramKind.UmlActivity => "ActivityDiagram",
                    DiagramKind.UmlStatechart => "StatechartDiagram",
                    DiagramKind.UmlComponent => "ComponentDiagram",
                    DiagramKind.UmlDeployment => "DeploymentDiagram",
                    _ => "ClassDiagram"
                };
            var e = Definition(tag, diagram.Id, diagram.Name, diagram.Name);
            e.Add(Attr("Comment", diagram.Description), Attr("AtomPD.PackageName", diagram.PackageName));
            PdmXmlExporter.AddPageSetup(e, diagram.PageSetup);
            var noteEndpoints = new Dictionary<string, XElement>(StringComparer.Ordinal);
            foreach (var annotation in diagram.Annotations)
            {
                if (BehaviorDiagramGraphicTypes.Write(annotation.Kind) is not { } type) continue;
                var graphic = Definition(type, annotation.Id);
                graphic.Add(Rect(annotation.X, annotation.Y, annotation.Width, annotation.Height), Attr("Text", annotation.Text),
                    Attr("AtomPD.Title", annotation.Title), Fill(annotation.FillColor), Fill(annotation.StrokeColor, "LineColor"));
                if (annotation.Kind == DiagramAnnotationKind.PackageBox)
                {
                    if (annotation.PackageId == null || !_packages.TryGetValue(annotation.PackageId, out var package))
                    {
                        package = Definition("Package", annotation.Id + "/package", annotation.Title, annotation.Title);
                        Append(PackageOwner(diagram.PackageId), "Packages", package);
                    }
                    graphic.Add(Ref("Object", package));
                }
                Append(e, "Symbols", graphic);
                noteEndpoints[annotation.Id] = graphic;
            }
            var shapes = new Dictionary<string, (XElement Element, DiagramNodeSymbol Shape)>(StringComparer.Ordinal);
            // 旧版工作台图纸只在全局泳道对象上存有几何；源文件图纸使用各自实际摆放的成员。
            if (_bpm && diagram.BpmDiagramType == null)
            {
                foreach (var lane in _document.BpmLanes.Where(lane=>!explicitParticipants.Contains(lane.Id)))
                {
                    var symbol = Definition("SwimlaneSymbol", diagram.Id + "/lane/" + lane.Id);
                    symbol.Add(Rect(lane.X, lane.Y, lane.Width, lane.Height), Fill(lane.AccentColor), Attr("AtomPD.LaneGeometry","1"), Ref("Object", _lanes[lane.Id]));
                    Append(e, "Symbols", symbol);
                }
            }
            foreach (var shape in diagram.NodeSymbols)
            {
                bool group = _bpm && shape.Kind==DiagramSymbolKind.BpmLaneGroup;
                if (!_nodes.TryGetValue(shape.ModelObjectId, out var obj) && !group) continue;
                string type = group
                    ? shape.NativeSymbolType == "SwimlaneGroupSymbol" ? "SwimlaneGroupSymbol" : "SwimlaneSubGroupSymbol"
                    : _bpm
                        ? BpmSymbolName(shape, obj!)
                        : diagram.Kind == DiagramKind.UmlSequence
                            ? obj!.Name == O + "Actor" ? "ActorSequenceSymbol" : "UMLObjectSequenceSymbol"
                            : SymbolTag(obj!);
                var symbol = Definition(type, shape.Id);
                if (shape.Kind is DiagramSymbolKind.BpmFileObject or DiagramSymbolKind.BpmExtendedObject && shape.NativeAppearance != null)
                    foreach (string key in BpmObjectDefinition.AppearanceAttributes)
                        if (shape.NativeAppearance.TryGetValue(key, out var value)) symbol.Add(Attr(key, value));
                symbol.Add(Rect(shape.X, shape.Y, shape.Width, shape.Height), Fill(shape.AccentColor), group ? null : Ref("Object", obj!));
                shapes.Add(shape.Id, (symbol, shape));
                noteEndpoints[shape.Id] = symbol;
                Append(e, "Symbols", symbol);
            }
            foreach (var edge in diagram.EdgeSymbols)
            {
                if (!_relations.TryGetValue(edge.ModelRelationId, out var rel) || !shapes.TryGetValue(edge.SourceNodeSymbolId, out var from)
                    || !shapes.TryGetValue(edge.TargetNodeSymbolId, out var to)) continue;
                string edgeType = _bpm && edge.NativeSymbolType=="MessageFlowSymbol" ? "MessageFlowSymbol" : SymbolTag(rel);
                var symbol = Definition(edgeType, edge.Id);
                if (rel.Name == O + "UseCaseAssociation") symbol.Add(Attr("ArrowStyle", "0"));
                if (rel.Name == O + "Dependency") symbol.Add(Attr("ArrowStyle", "8"));
                if (edgeType == "MessageSymbol" && edge.SequenceMessageDashed == true) symbol.Add(Attr("DashStyle", "2"));
                var points = new List<DiagramPoint>(edge.BendPoints);
                DiagramPoint? sourceAnchor = edge.SourceAnchor;
                DiagramPoint? targetAnchor = edge.TargetAnchor;
                if (rel.Name == O + "ResourceFlow")
                {
                    bool read = rel.Element(A + "ReadAccess")?.Value == "1";
                    if (read && IsBpmResource(_nodes[from.Shape.ModelObjectId]))
                    {
                        (from, to) = (to, from);
                        (sourceAnchor, targetAnchor) = (targetAnchor, sourceAnchor);
                        points.Reverse();
                    }
                    symbol.Add(Attr("ArrowStyle", read ? "2048" : "8"));
                }
                var end = targetAnchor ?? Anchor(to.Shape, points.LastOrDefault() ?? Center(from.Shape));
                var start = sourceAnchor ?? Anchor(from.Shape, points.FirstOrDefault() ?? Center(to.Shape));
                points.Insert(0, start);
                points.Add(end);
                var minX = points.Min(p => p.X);
                var minY = points.Min(p => p.Y);
                symbol.Add(Rect(minX, minY, points.Max(p => p.X) - minX, points.Max(p => p.Y) - minY),
                    Attr("ListOfPoints", "(" + string.Join(",", points.Select(p => Point(p.X, p.Y))) + ")"),
                    Attr("AtomPD.Label", edge.Label), Attr("AtomPD.SourceMultiplicity", edge.SourceCardinality),
                    Attr("AtomPD.TargetMultiplicity", edge.TargetCardinality), Ref("SourceSymbol", from.Element),
                    Ref("DestinationSymbol", to.Element), Ref(edgeType=="MessageFlowSymbol" ? "Flow" : "Object", rel));
                Append(e, "Symbols", symbol);
                noteEndpoints[edge.Id] = symbol;
            }
            foreach (var link in diagram.NoteLinks)
            {
                if (!noteEndpoints.TryGetValue(link.SourceId, out var from) || !noteEndpoints.TryGetValue(link.TargetId, out var to)) continue;
                var symbol = Definition("NoteLinkSymbol", link.Id);
                symbol.Add(Attr("Text", link.Label), Attr("ArrowStyle", "0"), Attr("DashStyle", "3"), Ref("SourceSymbol", from), Ref("DestinationSymbol", to));
                Append(e, "Symbols", symbol);
            }
            if (_bpm)
            {
                NestBpmSymbols(diagram,noteEndpoints);
                var owner=BpmOwner(diagram.BpmOwnerId ?? diagram.PackageId,e);
                string collection=tag=="ChoreographyDiagram" || (tag=="ConversationDiagram" && owner.Name==O+"Package") ? tag : tag+"s";
                Append(owner,collection,e);
            }
            else Append(PackageOwner(diagram.PackageId), tag + "s", e);
            var previousDefault = _model.Element(C + "DefaultDiagram");
            if (previousDefault == null) _model.Add(Ref("DefaultDiagram", e));
            else if (diagram.Id == _document.DefaultDiagramId) previousDefault.ReplaceWith(Ref("DefaultDiagram", e));
        }
    }

    private static string SymbolTag(XElement modelObject) => modelObject.Name.LocalName switch
    {
        "ProcessStart" => "StartSymbol", "ProcessEnd" => "EndSymbol", "Realization" => "GeneralizationSymbol",
        var name => name + "Symbol"
    };

    /// <summary>从画布坐标转换成 使用的左下、右上两点，沿源文件的 Y 轴向上。</summary>
    internal static XElement? Rect(double x, double y, double width, double height) =>
        Attr("Rect", "(" + Point(x, y + height) + "," + Point(x + width, y) + ")");

    internal static string Point(double x, double y) => FormattableString.Invariant(
        $"({x / DiagramPageSetup.DiagramUnitsPerPdmCoordinate:0.###},{-y / DiagramPageSetup.DiagramUnitsPerPdmCoordinate:0.###})");

    private static DiagramPoint Center(DiagramNodeSymbol node) => new(node.X + node.Width / 2, node.Y + node.Height / 2);

    private static DiagramPoint Anchor(DiagramNodeSymbol node, DiagramPoint toward)
    {
        var center = Center(node);
        double dx = toward.X - center.X, dy = toward.Y - center.Y;
        double scale = Math.Max(Math.Abs(dx) / Math.Max(node.Width / 2, 1), Math.Abs(dy) / Math.Max(node.Height / 2, 1));
        return scale == 0 ? center : new DiagramPoint(center.X + dx / scale, center.Y + dy / scale);
    }

    /// <summary>采用 BGR 整数存储图形填充颜色。</summary>
    internal static XElement? Fill(string? color, string key = "FillColor")
    {
        if (color?.Length != 7 || color[0] != '#' || !int.TryParse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)) return null;
        int bgr = (rgb & 255) << 16 | rgb & 0xff00 | rgb >> 16;
        return Attr(key, bgr.ToString(CultureInfo.InvariantCulture));
    }
}
