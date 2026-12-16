using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

public static partial class DmmNativeFormat
{
    /// <summary>三种原生图纸各自装载图符实例，连线按当前图的实际端点而非同名业务对象定位。</summary>
    private static Diagram ReadDiagram(XElement e, string? owner, Dictionary<string,XElement> definitions, Dictionary<string,DmmNode> nodes,
        Dictionary<string,DmmFlow> flows, PdmImportResult result, string source)
    {
        var diagram = new Diagram { Id = Stable(e), Name = Value(e,"Name") ?? e.Name.LocalName, NativeDiagramType = e.Name.LocalName,
            Kind = DiagramKind.DataMovement, PackageId = owner, PackageName = owner == null ? null : nodes.GetValueOrDefault(owner)?.Name,
            Description = Value(e,"Comment") ?? "", PageSetup = PdmDiagramPageSetupReader.Read(e) };
        var symbols = Members(e,"Symbols",definitions).Distinct().ToList();
        string? Ref(XElement symbol, string field) => Members(symbol, field, definitions).Select(Stable).FirstOrDefault();
        var present = new HashSet<string>();
        void Unsupported(XElement symbol) => result.Diagnostics.Add(new ModelDiagnostic("DMM203", DiagnosticSeverity.Warning,
            $"图纸“{diagram.Name}”中的 {symbol.Name.LocalName} 缺少可解析的对象或端点，原始图符已保留。", diagram.Id, source));
        foreach (var s in symbols.Where(s => !IsLineSymbol(s)))
        {
            var (x,y,w,h) = BehaviorModelXmlReader.Rectangle(s, present.Count);
            var type = s.Name.LocalName;
            if (type is "NoteSymbol" or "TextSymbol")
                diagram.Annotations.Add(new DiagramAnnotation { Id = Stable(s), Kind = type == "NoteSymbol" ? DiagramAnnotationKind.Note : DiagramAnnotationKind.FreeText,
                    Text = Value(s,"Text") ?? "", X = x, Y = y, Width = w, Height = h, FillColor = BehaviorModelXmlReader.Color(s), StrokeColor = BehaviorModelXmlReader.Color(s,"LineColor") });
            else if (Ref(s,"Object") is { } id && nodes.TryGetValue(id,out var obj))
                diagram.NodeSymbols.Add(new DiagramNodeSymbol { Id = Stable(s), ModelObjectId = id, Kind = SymbolKind(obj.NativeType, obj.NodeKind),
                    NativeSymbolType = type, X = x, Y = y, Width = w, Height = h, AccentColor = BehaviorModelXmlReader.Color(s) });
            else { Unsupported(s); continue; }
            present.Add(Stable(s));
        }
        foreach (var s in symbols.Where(IsLineSymbol))
        {
            string? from = Ref(s,"SourceSymbol"), to = Ref(s,"DestinationSymbol");
            if (from == null || to == null || !present.Contains(from) || !present.Contains(to)) { Unsupported(s); continue; }
            if (s.Name == O + "NoteLinkSymbol") diagram.NoteLinks.Add(new NoteLinkSymbol { Id = Stable(s), SourceId = from, TargetId = to });
            else if (Ref(s,"Object") is { } id && flows.TryGetValue(id,out var f))
            {
                var points = BehaviorModelXmlReader.Points(Value(s,"ListOfPoints"));
                diagram.EdgeSymbols.Add(new DiagramEdgeSymbol { Id = Stable(s), NativeSymbolType = s.Name.LocalName, ModelRelationId = id,
                    SourceNodeSymbolId = from, TargetNodeSymbolId = to, Label = f.Label, StyleKind = f.NativeType ?? "DmmFlow",
                    BendPoints = points.Count > 2 ? points[1..^1] : [] });
            }
            else Unsupported(s);
        }
        return diagram;
    }

    /// <summary>只有源文件的关系图符才按端点读取；其他未识别类型留在原稿。</summary>
    private static bool IsLineSymbol(XElement e) => e.Name.LocalName is "DataConnectionSymbol" or "DataFlowSymbol" or "ControlFlowSymbol" or "NoteLinkSymbol";

    /// <summary>图区分输入、输出、计算步骤和其余 DMM 对象；业务对象始终保留具体元类。</summary>
    internal static DiagramSymbolKind SymbolKind(string? type, string kind) => (kind is "Source" or "Target" or "Transform" ? kind : type ?? kind) switch
    {
        "DatabaseInput" or "XMLInput" or "WebServiceInput" or "Source" => DiagramSymbolKind.DmmSource,
        "DatabaseOutput" or "Target" => DiagramSymbolKind.DmmTarget,
        "DataProjection" or "DataFilter" or "DataSort" or "DataUnion" or "ScriptExecution" or "Transform" => DiagramSymbolKind.DmmTransform,
        _ => DiagramSymbolKind.DmmObject
    };
}
