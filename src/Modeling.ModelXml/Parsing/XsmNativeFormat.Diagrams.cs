using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Diagrams;
using Modeling.Domain.XmlSchema;

namespace Modeling.ModelXml.Parsing;

public static partial class XsmNativeFormat
{
    /// <summary>解析源文件 Symbols 集合，按图符自身引用还原连线；同一 XML 声明可在多张图上显示。</summary>
    private static Diagram ReadDiagram(XElement source, Dictionary<string, XElement> definitions, Dictionary<string, XsmItem> items, PdmImportResult result, string sourceName)
    {
        var diagram = new Diagram
        {
            Id = Stable(source), Name = Value(source, "Name") ?? "XML Diagram", Kind = DiagramKind.XmlSchema,
            Description = Value(source, "Comment") ?? "", PageSetup = PdmDiagramPageSetupReader.Read(source)
        };
        var symbols = source.Element(C + "Symbols")?.Elements().Select(s => Resolve(s, definitions)).OfType<XElement>().Distinct().ToList() ?? [];
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (var symbol in symbols)
        {
            string type = symbol.Name.LocalName, id = Stable(symbol);
            if (type is "CollectionLinkSymbol" or "NoteLinkSymbol") continue;
            var (x, y, width, height) = BehaviorModelXmlReader.Rectangle(symbol, present.Count);
            var fill = BehaviorModelXmlReader.Color(symbol);
            if (type is "NoteSymbol" or "TextSymbol")
                diagram.Annotations.Add(new DiagramAnnotation { Id = id, Kind = type == "NoteSymbol" ? DiagramAnnotationKind.Note : DiagramAnnotationKind.FreeText,
                    Text = Value(symbol, "Text") ?? "", X = x, Y = y, Width = width, Height = height, FillColor = fill,
                    StrokeColor = BehaviorModelXmlReader.Color(symbol, "LineColor") });
            else if (Resolve(symbol.Element(C + "Object")?.Elements().FirstOrDefault(), definitions) is { } obj && items.TryGetValue(Stable(obj), out var item))
                diagram.NodeSymbols.Add(new DiagramNodeSymbol { Id = id, ModelObjectId = item.Id, Kind = SymbolKind(item.Kind),
                    NativeSymbolType = type, X = x, Y = y, Width = width, Height = height, AccentColor = fill });
            else
            {
                result.Diagnostics.Add(new ModelDiagnostic("XSM202", DiagnosticSeverity.Warning, $"图纸“{diagram.Name}”的 {type} 保留在原文件，未解析对应声明。", location: sourceName));
                continue;
            }
            present.Add(id);
        }
        foreach (var link in symbols.Where(s => s.Name.LocalName is "NoteLinkSymbol" or "CollectionLinkSymbol"))
        {
            string? End(string field) => Resolve(link.Element(C + field)?.Elements().FirstOrDefault(), definitions) is { } end ? Stable(end) : null;
            var from = End("SourceSymbol"); var to = End("DestinationSymbol");
            if (from == null || to == null || !present.Contains(from) || !present.Contains(to))
            {
                result.Diagnostics.Add(new ModelDiagnostic("XSM203", DiagnosticSeverity.Warning, $"图纸“{diagram.Name}”的连线端点缺失，原数据保留。", location: sourceName));
                continue;
            }
            var id = Stable(link);
            if (link.Name == O + "NoteLinkSymbol") diagram.NoteLinks.Add(new NoteLinkSymbol { Id = id, SourceId = from, TargetId = to });
            else
            {
                var points = BehaviorModelXmlReader.Points(Value(link, "ListOfPoints"));
                diagram.EdgeSymbols.Add(new DiagramEdgeSymbol { Id = id, ModelRelationId = id, SourceNodeSymbolId = from, TargetNodeSymbolId = to,
                    StyleKind = "XsmCollection", NativeSymbolType = link.Name.LocalName, BendPoints = points.Count > 2 ? points[1..^1] : [] });
            }
        }
        return diagram;
    }

    private static DiagramSymbolKind SymbolKind(XsmNodeKind kind) => kind switch
    {
        XsmNodeKind.ComplexType => DiagramSymbolKind.XsmComplexType, XsmNodeKind.SimpleType => DiagramSymbolKind.XsmSimpleType,
        XsmNodeKind.Group => DiagramSymbolKind.XsmGroup, XsmNodeKind.GroupParticle => DiagramSymbolKind.XsmGroupParticle,
        XsmNodeKind.Attribute => DiagramSymbolKind.XsmAttribute, XsmNodeKind.AttributeGroup => DiagramSymbolKind.XsmAttributeGroup,
        XsmNodeKind.Any or XsmNodeKind.AnyAttribute => DiagramSymbolKind.XsmAny, _ => DiagramSymbolKind.XsmElement
    };
}
