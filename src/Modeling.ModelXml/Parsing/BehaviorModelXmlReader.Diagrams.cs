using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

internal sealed partial class BehaviorModelXmlReader
{
    /// <summary>解析源文件图元的 Y 轴向上坐标、嵌套泳道与连线的源/目标图符（不同于业务对象引用）。</summary>
    private void ReadDiagrams()
    {
        string[] diagramTypes = _bpm
            ? ["BusinessProcessDiagram", "ChoreographyDiagram", "ConversationDiagram", "ProcessServiceDiagram"]
            : ["ClassDiagram", "UseCaseDiagram", "SequenceDiagram", "ActivityDiagram", "StatechartDiagram", "ComponentDiagram", "DeploymentDiagram"];
        var definitions = Of(diagramTypes).ToArray();
        var ignored = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in definitions)
        {
            var diagram = new Diagram { Id = Stable(e), Kind = _bpm ? DiagramKind.BusinessProcess :
                e.Name.LocalName switch
                {
                    "UseCaseDiagram" => DiagramKind.UmlUseCase,
                    "SequenceDiagram" => DiagramKind.UmlSequence,
                    "ActivityDiagram" => DiagramKind.UmlActivity,
                    "StatechartDiagram" => DiagramKind.UmlStatechart,
                    "ComponentDiagram" => DiagramKind.UmlComponent,
                    "DeploymentDiagram" => DiagramKind.UmlDeployment,
                    _ => DiagramKind.UmlClass
                },
                PackageId = PackageOf(e), BpmOwnerId = _bpm ? _bpmOwners.GetValueOrDefault(XmlId(e)) : null,
                BpmDiagramType = _bpm ? e.Name.LocalName : null,
                Name = Name(e), Description = A(e, "Comment") ?? "", PageSetup = PdmDiagramPageSetupReader.Read(e),
                PackageName = A(e, "AtomPD.PackageName") ?? e.Ancestors(O + "Package").Select(Name).FirstOrDefault() };
            var symbols = e.Element(C + "Symbols")?.Descendants().Where(x => x.Name.Namespace == O && x.Name.LocalName.EndsWith("Symbol", StringComparison.Ordinal)
                && (!_bpm || x.Parent?.Name.LocalName is "Symbols" or "SubSymbols" or "MessageSymbol")
                && x.Ancestors().FirstOrDefault(p => p.Name.Namespace == O && p.Name.LocalName.EndsWith("Diagram", StringComparison.Ordinal)) == e)
                .Select(x => PdmXmlNamespaces.GetReferenceId(x)).OfType<string>().Distinct(StringComparer.Ordinal)
                .Where(_definitions.ContainsKey).Select(id => _definitions[id]).ToArray() ?? [];
            Dictionary<string, DiagramNodeSymbol> local = new(StringComparer.Ordinal);
            foreach (var sym in symbols)
            {
                string? target = Ref(sym, "Object") ?? (_bpm ? Ref(sym,"Flow") : null);
                var rect = Rectangle(sym, diagram.NodeSymbols.Count);
                bool isSequence = diagram.Kind == DiagramKind.UmlSequence;
                if (isSequence && ReadSequenceFrame(sym, target, diagram, rect)) continue;
                // 有业务定义的文件/扩展图符必须进入对象与端点索引。旧文件中无 Object 的纯标注仍按原记法读取。
                bool boundBpmObject = _bpm && target != null && _nodes.TryGetValue(target, out var bound)
                    && bound.Kind is DiagramSymbolKind.BpmFileObject or DiagramSymbolKind.BpmExtendedObject;
                if (!boundBpmObject && BehaviorDiagramGraphicTypes.Read(sym.Name.LocalName) is { } graphic)
                {
                    var model = target == null ? null : _definitions.GetValueOrDefault(target);
                    diagram.Annotations.Add(new DiagramAnnotation { Id = Stable(sym), Kind = graphic,
                        PackageId = model?.Name == O + "Package" ? Stable(model) : null,
                        Title = A(sym, "AtomPD.Title") ?? (model == null ? "" : Name(model)), Text = A(sym, "Text") ?? "",
                        FillColor = Color(sym), StrokeColor = Color(sym, "LineColor"), X = rect.X, Y = rect.Y, Width = rect.Width, Height = rect.Height });
                }
                else if (_bpm && ReadBpmParticipantOrGroup(sym,target,rect,diagram,local)) continue;
                else if (target == null && sym.Name.LocalName is "NoteLinkSymbol" or "LinkSymbol" or "LifelineSymbol" or "ActivationSymbol") continue;
                else if (target == null) ignored.Add(sym.Name.LocalName);
                else if (_nodes.TryGetValue(target, out var node))
                {
                    var shape = new DiagramNodeSymbol { Id = Stable(sym), ModelObjectId = node.Id, Kind = node.Kind,
                        NativeSymbolType = _bpm || diagram.Kind == DiagramKind.UmlSequence ? sym.Name.LocalName : null,
                        ParentSymbolId = _bpm ? BpmParentSymbol(sym) : null,
                        X = rect.X, Y = rect.Y, Width = rect.Width, Height = rect.Height,
                        AccentColor = isSequence ? Color(sym, "LineColor") ?? Color(sym) : Color(sym) };
                    if (isSequence && node.Kind == DiagramSymbolKind.UmlLifeline)
                        shape.SequenceLifelineEndOffset = ReadLifelineEndOffset(sym, rect.Y, rect.Height);
                    if (node.Kind is DiagramSymbolKind.BpmFileObject or DiagramSymbolKind.BpmExtendedObject)
                        shape.NativeAppearance = sym.Elements().Where(v => v.Name.Namespace == PdmXmlNamespaces.AttributeNs
                            && BpmObjectDefinition.AppearanceAttributes.Contains(v.Name.LocalName)).ToDictionary(v => v.Name.LocalName, v => v.Value);
                    diagram.NodeSymbols.Add(shape);
                    local[XmlId(sym)] = shape;
                }
                else if (_lanes.TryGetValue(target, out var laneId) && sym.Name.LocalName == "SwimlaneSymbol")
                {
                    var lane = _doc.BpmLanes.First(l => l.Id == laneId);
                    lane.X = rect.X; lane.Y = rect.Y; lane.Width = rect.Width; lane.Height = rect.Height;
                    if (Color(sym) is { } color) lane.AccentColor = color;
                }
                else if (!_relations.ContainsKey(target)) ignored.Add(sym.Name.LocalName);
            }
            foreach (var sym in symbols)
            {
                if (sym.Name.LocalName is "NoteLinkSymbol" or "LinkSymbol")
                {
                    string? Endpoint(string role) => Ref(sym, role) is { } id && _definitions.TryGetValue(id, out var targetSymbol)
                        && (local.ContainsKey(id) || diagram.Annotations.Any(a => a.Id == Stable(targetSymbol))) ? Stable(targetSymbol) : null;
                    if (Endpoint("SourceSymbol") is { } start && Endpoint("DestinationSymbol") is { } end)
                        diagram.NoteLinks.Add(new NoteLinkSymbol { Id = Stable(sym), SourceId = start, TargetId = end, Label = A(sym, "Text") ?? "" });
                    else ignored.Add(sym.Name.LocalName);
                    continue;
                }
                if ((Ref(sym,"Object") ?? (_bpm ? Ref(sym,"Flow") : null)) is not { } target || !_relations.TryGetValue(target, out var rel)) continue;
                string? from = Ref(sym, "SourceSymbol"), to = Ref(sym, "DestinationSymbol");
                DiagramNodeSymbol? ResolveLocalSymbol(string? xmlSymId)
                {
                    if (xmlSymId == null) return null;
                    if (local.TryGetValue(xmlSymId, out var direct)) return direct;
                    // 时序图中的 MessageSymbol 端点可能落在嵌套于生命线内的 ActivationSymbol 或 LifelineSymbol 上，沿祖先图符向上解析宿主生命线。
                    if (_definitions.TryGetValue(xmlSymId, out var nestedSym))
                    {
                        foreach (var ancestor in nestedSym.Ancestors())
                        {
                            if (ancestor.Name.Namespace == O && ancestor.Attribute("Id")?.Value is { } ancId && local.TryGetValue(ancId, out var host))
                                return host;
                        }
                    }
                    return null;
                }
                if (ResolveLocalSymbol(from) is not { } src || ResolveLocalSymbol(to) is not { } dst)
                {
                    Warn(_bpm ? "BPM203" : "OOM203", $"连线图符“{rel.Label}”的一端不在当前图纸中，已跳过。", sym);
                    continue;
                }
                // 完整保留源文件连线起点/终点锚点与中间折点，确保往返导入导出与画布渲染与源文件对齐。
                var points = Points(A(sym, "ListOfPoints"));
                // SAP 资源流始终从活动开始存图符点列，读箭头画在起点；画布箭头固定画在终点。
                if (rel.Style == "BpmResourceFlow" && src.ModelObjectId == _nodes[rel.To].Id && dst.ModelObjectId == _nodes[rel.From].Id)
                {
                    (src, dst) = (dst, src);
                    points.Reverse();
                }
                diagram.EdgeSymbols.Add(new DiagramEdgeSymbol { Id = Stable(sym), ModelRelationId = rel.Id, SourceNodeSymbolId = src.Id,
                    TargetNodeSymbolId = dst.Id, Label = A(sym, "AtomPD.Label") ?? rel.Label, StyleKind = rel.Style,
                    SequenceMessageDashed = diagram.Kind == DiagramKind.UmlSequence && sym.Name == O + "MessageSymbol"
                        ? A(sym, "DashStyle") is "2" or "3" or "4" or "5" : null,
                    NativeSymbolType = _bpm ? sym.Name.LocalName : null, ParentSymbolId = _bpm ? BpmParentSymbol(sym) : null,
                    SourceCardinality = A(sym, "AtomPD.SourceMultiplicity") ?? rel.SourceCard,
                    TargetCardinality = A(sym, "AtomPD.TargetMultiplicity") ?? rel.TargetCard,
                    SourceAnchor = points.Count >= 2 ? points[0] : null,
                    TargetAnchor = points.Count >= 2 ? points[^1] : null,
                    BendPoints = points.Count > 2 ? points.GetRange(1, points.Count - 2) : [] });
            }
            _doc.Diagrams.Add(diagram);
        }
        if (_doc.Diagrams.Count == 0) _doc.Diagrams.Add(CreateFallbackDiagram());
        else
        {
            string? defaultRef = Ref(_model, "DefaultDiagram");
            string? preferred = defaultRef != null && _definitions.TryGetValue(defaultRef, out var selected) ? Stable(selected) : null;
            if (_doc.Diagrams.Any(d => d.Id == preferred)) _doc.DefaultDiagramId = preferred;
            var first = _doc.Diagrams.FirstOrDefault(d => d.Id == preferred && d.NodeSymbols.Count > 0)
                ?? _doc.Diagrams.FirstOrDefault(d => d.NodeSymbols.Count > 0);
            if (first != null && _doc.Diagrams[0] != first) { _doc.Diagrams.Remove(first); _doc.Diagrams.Insert(0, first); }
        }
        foreach (var label in _definitions.Values.Where(x => x.Name.LocalName.EndsWith("Diagram", StringComparison.Ordinal))
            .Select(x => x.Name.LocalName).Distinct().Except(diagramTypes)) ignored.Add(label);
        if (ignored.Count > 0)
            _result.Diagnostics.Add(new ModelDiagnostic(_bpm ? "BPM204" : "OOM204", DiagnosticSeverity.Warning,
                $"部分图纸或图符种类尚未映射：{string.Join("、", ignored.Order(StringComparer.Ordinal))}。", location: _source));
    }

    /// <summary>仅无图纸的旧版导出或独立模型文件自动生成一张可操作的对象图。</summary>
    private Diagram CreateFallbackDiagram()
    {
        bool onlyUseCases = _nodes.Count > 0 && _nodes.Values.All(n => n.Kind is DiagramSymbolKind.UmlActor or DiagramSymbolKind.UmlUseCase);
        var diagram = new Diagram { Name = _doc.DisplayName, Kind = _bpm ? DiagramKind.BusinessProcess : onlyUseCases ? DiagramKind.UmlUseCase : DiagramKind.UmlClass };
        Dictionary<string, string> symbolIds = new(StringComparer.Ordinal);
        foreach (var (xmlId, (id, kind)) in _nodes)
        {
            int i = diagram.NodeSymbols.Count;
            var symbol = new DiagramNodeSymbol { ModelObjectId = id, Kind = kind, X = 60 + i % 4 * 295, Y = 60 + i / 4 * 195,
                Width = _bpm ? 148 : 250, Height = _bpm ? 68 : 130 };
            diagram.NodeSymbols.Add(symbol);
            symbolIds[xmlId] = symbol.Id;
        }
        foreach (var r in _relations.Values)
            diagram.EdgeSymbols.Add(new DiagramEdgeSymbol { ModelRelationId = r.Id, SourceNodeSymbolId = symbolIds[r.From], TargetNodeSymbolId = symbolIds[r.To],
                StyleKind = r.Style, Label = r.Label, SourceCardinality = r.SourceCard, TargetCardinality = r.TargetCard });
        return diagram;
    }

    /// <summary>从带符号点对读取图纸坐标并翻转 Y 轴，保持形状和连线相对位置。</summary>
    internal static List<DiagramPoint> Points(string? text)
    {
        List<DiagramPoint> result = [];
        if (text == null) return result;
        foreach (Match m in CoordinatePair().Matches(text))
        {
            if (double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                && double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
                && double.IsFinite(x) && double.IsFinite(y))
                result.Add(new DiagramPoint(Math.Round(x * DiagramPageSetup.DiagramUnitsPerPdmCoordinate, 3), Math.Round(-y * DiagramPageSetup.DiagramUnitsPerPdmCoordinate, 3)));
        }
        return result;
    }

    internal static (double X, double Y, double Width, double Height) Rectangle(XElement e, int index)
    {
        var points = Points(A(e, "Rect"));
        if (points.Count < 2) return (60 + index % 4 * 290, 60 + index / 4 * 190, 220, 110);
        return (Math.Min(points[0].X, points[1].X), Math.Min(points[0].Y, points[1].Y),
            Math.Max(1, Math.Abs(points[0].X - points[1].X)), Math.Max(1, Math.Abs(points[0].Y - points[1].Y)));
    }

    internal static string? Color(XElement e, string key = "FillColor")
    {
        if (!int.TryParse(A(e, key), out int value) || value is < 0 or > 0xffffff) return null;
        return $"#{value & 255:X2}{(value >> 8) & 255:X2}{(value >> 16) & 255:X2}";
    }

    [GeneratedRegex(@"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)")]
    private static partial Regex CoordinatePair();
}
