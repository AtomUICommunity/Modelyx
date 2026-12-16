using System.Xml.Linq;
using Modeling.Domain.Diagrams;
using Modeling.ModelXml.Export;
using static Modeling.ModelXml.Parsing.DmmNativeFormat;

namespace Modeling.ModelXml.Parsing;

internal sealed partial class DmmNativeWriter
{
    /// <summary>同步 DMM 原生图纸、图符位置、连线路由与页设置，保留源文件未触碰的样式和未知图符。</summary>
    /// <param name="diagrams">待同步的数据移动模型图纸列表。</param>
    private void WriteDiagrams(List<Diagram> diagrams)
    {
        var before = _before?.Diagrams.ToDictionary(d => d.Id) ?? [];
        foreach (var d in diagrams)
        {
            var old = before.GetValueOrDefault(d.Id);
            string diagramType = !string.IsNullOrWhiteSpace(d.NativeDiagramType) && DiagramCollections.ContainsKey(d.NativeDiagramType)
                ? d.NativeDiagramType
                : "DataMovementDiagram";
            var e = Ensure(d.Id, diagramType);
            Place(e, Parent(d.PackageId), DiagramCollections[diagramType], old == null || old.PackageId != d.PackageId);
            if (old == null) Set(e, "Code", d.Name);
            if (old?.Name != d.Name) Set(e, "Name", d.Name);
            if (old?.Description != d.Description) Set(e, "Comment", string.IsNullOrEmpty(d.Description) ? null : d.Description);
            if (old?.PageSetup != d.PageSetup)
            {
                var settings = new XElement("settings");
                PdmXmlExporter.AddPageSetup(settings, d.PageSetup);
                foreach (var field in settings.Elements())
                {
                    if (field.Name == A + "DisplayPreferences") continue;
                    Set(e, field.Name.LocalName, field.Value);
                }
            }
            WriteSymbols(e, d, old);
        }

        RemoveMissing(before.Keys, diagrams.Select(d => d.Id));
    }

    /// <summary>同步单张 DMM 图纸上的节点图符、批注、关系连线和批注连线。</summary>
    /// <param name="diagram">目标图纸 XML 元素。</param>
    /// <param name="d">当前图纸领域模型。</param>
    /// <param name="original">导入时的原始图纸快照。</param>
    private void WriteSymbols(XElement diagram, Diagram d, Diagram? original)
    {
        XElement Symbol(string id, string type, bool isNew)
        {
            var e = Ensure(id, type);
            if (isNew) Collection(diagram, "Symbols").Add(e);
            return e;
        }

        var positions = new Dictionary<string, DiagramPoint>(StringComparer.Ordinal);
        var previousNodes = original?.NodeSymbols.ToDictionary(s => s.Id) ?? [];
        foreach (var n in d.NodeSymbols)
        {
            var old = previousNodes.GetValueOrDefault(n.Id);
            if (!_objects.TryGetValue(n.ModelObjectId, out var obj))
            {
                throw new InvalidDataException($"图纸“{d.Name}”中的 DMM 节点图符找不到底层对象 {n.ModelObjectId}。");
            }

            string type = n.NativeSymbolType ?? obj.Name.LocalName + "Symbol";
            var e = Symbol(n.Id, type, old == null);
            if (old == null || old.ModelObjectId != n.ModelObjectId) Reference(e, "Object", n.ModelObjectId);
            if (old == null || (n.X, n.Y, n.Width, n.Height) != (old.X, old.Y, old.Width, old.Height))
            {
                SetRect(e, n.X, n.Y, n.Width, n.Height);
            }
            if (old?.AccentColor != n.AccentColor) Set(e, "FillColor", BehaviorModelXmlWriter.Fill(n.AccentColor)?.Value);
            positions[n.Id] = new DiagramPoint(n.X + n.Width / 2, n.Y + n.Height / 2);
        }

        var oldNotes = original?.Annotations.ToDictionary(a => a.Id) ?? [];
        foreach (var a in d.Annotations)
        {
            var old = oldNotes.GetValueOrDefault(a.Id);
            var e = Symbol(a.Id, a.Kind == DiagramAnnotationKind.FreeText ? "TextSymbol" : "NoteSymbol", old == null);
            if (old?.Text != a.Text) Set(e, "Text", a.Text);
            if (old == null || (a.X, a.Y, a.Width, a.Height) != (old.X, old.Y, old.Width, old.Height))
            {
                SetRect(e, a.X, a.Y, a.Width, a.Height);
            }
            if (old?.FillColor != a.FillColor) Set(e, "FillColor", BehaviorModelXmlWriter.Fill(a.FillColor)?.Value);
            if (old?.StrokeColor != a.StrokeColor) Set(e, "LineColor", BehaviorModelXmlWriter.Fill(a.StrokeColor)?.Value);
            positions[a.Id] = new DiagramPoint(a.X + a.Width / 2, a.Y + a.Height / 2);
        }

        var oldLines = original?.EdgeSymbols.ToDictionary(l => l.Id) ?? [];
        foreach (var line in d.EdgeSymbols)
        {
            var old = oldLines.GetValueOrDefault(line.Id);
            if (!_objects.TryGetValue(line.ModelRelationId, out var flow))
            {
                throw new InvalidDataException($"图纸“{d.Name}”中的 DMM 连线图符找不到关系 {line.ModelRelationId}。");
            }

            string type = line.NativeSymbolType ?? flow.Name.LocalName + "Symbol";
            var e = Symbol(line.Id, type, old == null);
            if (old == null || old.ModelRelationId != line.ModelRelationId) Reference(e, "Object", line.ModelRelationId);
            if (old?.SourceNodeSymbolId != line.SourceNodeSymbolId) Reference(e, "SourceSymbol", line.SourceNodeSymbolId);
            if (old?.TargetNodeSymbolId != line.TargetNodeSymbolId) Reference(e, "DestinationSymbol", line.TargetNodeSymbolId);
            if (old == null || old.SourceNodeSymbolId != line.SourceNodeSymbolId || old.TargetNodeSymbolId != line.TargetNodeSymbolId
                || !old.BendPoints.Select(p => (p.X, p.Y)).SequenceEqual(line.BendPoints.Select(p => (p.X, p.Y)))
                || Moved(line.SourceNodeSymbolId) || Moved(line.TargetNodeSymbolId))
            {
                Route(e, line.SourceNodeSymbolId, line.TargetNodeSymbolId, line.BendPoints, line.SourceAnchor, line.TargetAnchor);
            }
        }

        var oldLinks = original?.NoteLinks.ToDictionary(l => l.Id) ?? [];
        foreach (var link in d.NoteLinks)
        {
            var old = oldLinks.GetValueOrDefault(link.Id);
            var e = Symbol(link.Id, "NoteLinkSymbol", old == null);
            if (old?.SourceId != link.SourceId) Reference(e, "SourceSymbol", link.SourceId);
            if (old?.TargetId != link.TargetId) Reference(e, "DestinationSymbol", link.TargetId);
            if (old == null || old.SourceId != link.SourceId || old.TargetId != link.TargetId || Moved(link.SourceId) || Moved(link.TargetId))
            {
                Route(e, link.SourceId, link.TargetId, [], null, null);
            }
        }

        RemoveMissing(
            previousNodes.Keys.Concat(oldNotes.Keys).Concat(oldLines.Keys).Concat(oldLinks.Keys),
            positions.Keys.Concat(d.EdgeSymbols.Select(l => l.Id)).Concat(d.NoteLinks.Select(l => l.Id)));

        bool Moved(string id)
        {
            if (!positions.TryGetValue(id, out var pos)) return false;
            if (previousNodes.TryGetValue(id, out var node)) return node.X + node.Width / 2 != pos.X || node.Y + node.Height / 2 != pos.Y;
            return oldNotes.TryGetValue(id, out var note) && (note.X + note.Width / 2 != pos.X || note.Y + note.Height / 2 != pos.Y);
        }

        void Route(XElement e, string source, string target, IEnumerable<DiagramPoint> bends, DiagramPoint? sourceAnchor, DiagramPoint? targetAnchor)
        {
            if (!positions.TryGetValue(source, out var a) || !positions.TryGetValue(target, out var b))
            {
                throw new InvalidDataException("DMM 图纸连线端点缺失。");
            }

            DiagramPoint start = sourceAnchor ?? a;
            DiagramPoint end = targetAnchor ?? b;
            var points = bends.Prepend(start).Append(end).ToArray();
            Set(e, "ListOfPoints", "(" + string.Join(",", points.Select(p => BehaviorModelXmlWriter.Point(p.X, p.Y))) + ")");
            double minX = points.Min(p => p.X), minY = points.Min(p => p.Y);
            SetRect(e, minX, minY, points.Max(p => p.X) - minX, points.Max(p => p.Y) - minY);
        }
    }

    /// <summary>按源文件坐标系写出图符矩形边界。</summary>
    /// <param name="e">图符 XML 元素。</param>
    /// <param name="x">左上角横坐标。</param>
    /// <param name="y">左上角纵坐标。</param>
    /// <param name="width">宽度。</param>
    /// <param name="height">高度。</param>
    private static void SetRect(XElement e, double x, double y, double width, double height) =>
        Set(e, "Rect", BehaviorModelXmlWriter.Rect(x, y, width, height)?.Value);
}
