using System.Xml.Linq;
using Modeling.Domain.Diagrams;
using Modeling.ModelXml.Export;
using static Modeling.ModelXml.Parsing.XsmNativeFormat;

namespace Modeling.ModelXml.Parsing;

internal sealed partial class XsmNativeWriter
{
    /// <summary>只覆盖已编辑的几何或绑定，未触碰的源文件字体、线型、布局、路由和打印参数保留。</summary>
    private void WriteDiagrams()
    {
        var before = _before?.Diagrams.ToDictionary(d => d.Id) ?? [];
        var diagrams = _doc.Diagrams.Where(d => d.Kind == DiagramKind.XmlSchema).ToArray();
        foreach (var d in diagrams)
        {
            var old = before.GetValueOrDefault(d.Id);
            var e = Ensure(d.Id, "XMLDiagram");
            if (old == null) { Collection(_model, "XsmDiagrams").Add(e); Set(e, "Code", d.Name); }
            if (old?.Name != d.Name) Set(e, "Name", d.Name);
            if (old?.Description != d.Description) Set(e, "Comment", NullIfEmpty(d.Description));
            if (old?.PageSetup != d.PageSetup)
            {
                var settings = new XElement("settings");
                PdmXmlExporter.AddPageSetup(settings, d.PageSetup);
                foreach (var field in settings.Elements())
                {
                    if (field.Name == A + "DisplayPreferences")
                    {
                        // 只更新分页显示开关，源文件庞大的其它 DisplayPreferences 项仍保持原样。
                        const string key = "ShowPageDelimiters";
                        string current = Value(e, "DisplayPreferences") ?? "";
                        var lines = current.Replace("\r\n", "\n").Split('\n').ToList();
                        var flag = field.Value.Split('\n').Select(s => s.Trim()).FirstOrDefault(s => s.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
                        if (flag == null) continue;
                        int index = lines.FindIndex(s => s.TrimStart().StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
                        if (index >= 0) lines[index] = flag; else lines.Add(flag);
                        Set(e, "DisplayPreferences", string.Join("\n", lines));
                    }
                    else Set(e, field.Name.LocalName, field.Value);
                }
            }
            WriteSymbols(e, d, old);
        }
        foreach (var id in before.Keys.Except(diagrams.Select(d => d.Id))) Remove(id);
        string? preferred = _doc.DefaultDiagramId ?? (_before == null ? diagrams.FirstOrDefault()?.Id : null);
        if (preferred != _before?.DefaultDiagramId) Reference(_model, "DefaultDiagram", preferred);
    }

    private void WriteSymbols(XElement diagram, Diagram d, Diagram? original)
    {
        XElement Symbol(string id, string type, bool isNew)
        {
            var e = Ensure(id, type);
            if (isNew) Collection(diagram, "Symbols").Add(e);
            return e;
        }
        var positions = new Dictionary<string, DiagramPoint>();
        var previousNodes = original?.NodeSymbols.ToDictionary(s => s.Id) ?? [];
        foreach (var n in d.NodeSymbols)
        {
            var old = previousNodes.GetValueOrDefault(n.Id);
            var item = _objects.GetValueOrDefault(n.ModelObjectId);
            if (item == null) throw new InvalidDataException($"图纸“{d.Name}”的 XML 图符找不到声明。");
            string type = item.Name.LocalName == "Group" ? "ItemGroupSymbol" : item.Name.LocalName + "Symbol";
            var e = Symbol(n.Id, type, old == null);
            if (old == null || old.ModelObjectId != n.ModelObjectId) Reference(e, "Object", n.ModelObjectId);
            if (old != null && old.Kind != n.Kind) e.Name = O + type;
            if (old == null || (n.X, n.Y, n.Width, n.Height) != (old.X, old.Y, old.Width, old.Height))
                SetRect(e, n.X, n.Y, n.Width, n.Height);
            if (old?.AccentColor != n.AccentColor) Set(e, "FillColor", BehaviorModelXmlWriter.Fill(n.AccentColor)?.Value);
            positions[n.Id] = new(n.X + n.Width / 2, n.Y + n.Height / 2);
        }
        var oldNotes = original?.Annotations.ToDictionary(n => n.Id) ?? [];
        foreach (var n in d.Annotations)
        {
            var old = oldNotes.GetValueOrDefault(n.Id);
            var e = Symbol(n.Id, n.Kind == DiagramAnnotationKind.FreeText ? "TextSymbol" : "NoteSymbol", old == null);
            if (old?.Text != n.Text) Set(e, "Text", n.Text);
            if (old == null || (n.X, n.Y, n.Width, n.Height) != (old.X, old.Y, old.Width, old.Height)) SetRect(e, n.X, n.Y, n.Width, n.Height);
            if (old?.FillColor != n.FillColor) Set(e, "FillColor", BehaviorModelXmlWriter.Fill(n.FillColor)?.Value);
            if (old?.StrokeColor != n.StrokeColor) Set(e, "LineColor", BehaviorModelXmlWriter.Fill(n.StrokeColor)?.Value);
            positions[n.Id] = new(n.X + n.Width / 2, n.Y + n.Height / 2);
        }
        var oldLines = original?.EdgeSymbols.ToDictionary(n => n.Id) ?? [];
        foreach (var line in d.EdgeSymbols)
        {
            var old = oldLines.GetValueOrDefault(line.Id);
            var e = Symbol(line.Id, "CollectionLinkSymbol", old == null);
            if (old?.SourceNodeSymbolId != line.SourceNodeSymbolId) Reference(e, "SourceSymbol", line.SourceNodeSymbolId);
            if (old?.TargetNodeSymbolId != line.TargetNodeSymbolId) Reference(e, "DestinationSymbol", line.TargetNodeSymbolId);
            if (old == null || old.SourceNodeSymbolId != line.SourceNodeSymbolId || old.TargetNodeSymbolId != line.TargetNodeSymbolId ||
                !old.BendPoints.Select(p => (p.X, p.Y)).SequenceEqual(line.BendPoints.Select(p => (p.X, p.Y))) ||
                Moved(line.SourceNodeSymbolId) || Moved(line.TargetNodeSymbolId))
                Route(e, line.SourceNodeSymbolId, line.TargetNodeSymbolId, line.BendPoints);
        }
        var oldLinks = original?.NoteLinks.ToDictionary(n => n.Id) ?? [];
        foreach (var link in d.NoteLinks)
        {
            var old = oldLinks.GetValueOrDefault(link.Id);
            var e = Symbol(link.Id, "NoteLinkSymbol", old == null);
            if (old?.SourceId != link.SourceId) Reference(e, "SourceSymbol", link.SourceId);
            if (old?.TargetId != link.TargetId) Reference(e, "DestinationSymbol", link.TargetId);
            if (old == null || old.SourceId != link.SourceId || old.TargetId != link.TargetId || Moved(link.SourceId) || Moved(link.TargetId))
                Route(e, link.SourceId, link.TargetId, []);
        }
        foreach (var id in previousNodes.Keys.Concat(oldNotes.Keys).Concat(oldLines.Keys).Concat(oldLinks.Keys)
            .Except(positions.Keys.Concat(d.EdgeSymbols.Select(l => l.Id)).Concat(d.NoteLinks.Select(l => l.Id)))) Remove(id);

        bool Moved(string id)
        {
            if (!positions.TryGetValue(id, out var position)) return false;
            if (previousNodes.TryGetValue(id, out var node)) return node.X + node.Width / 2 != position.X || node.Y + node.Height / 2 != position.Y;
            return oldNotes.TryGetValue(id, out var note) && (note.X + note.Width / 2 != position.X || note.Y + note.Height / 2 != position.Y);
        }
        void Route(XElement e, string source, string target, IEnumerable<DiagramPoint> bends)
        {
            if (!positions.TryGetValue(source, out var a) || !positions.TryGetValue(target, out var b)) throw new InvalidDataException("XML 图纸连线端点缺失。");
            var points = bends.Prepend(a).Append(b).ToArray();
            Set(e, "ListOfPoints", "(" + string.Join(",", points.Select(p => BehaviorModelXmlWriter.Point(p.X, p.Y))) + ")");
            double x = points.Min(p => p.X), y = points.Min(p => p.Y);
            SetRect(e, x, y, points.Max(p => p.X) - x, points.Max(p => p.Y) - y);
        }
    }

    private static void SetRect(XElement e, double x, double y, double width, double height) =>
        Set(e, "Rect", BehaviorModelXmlWriter.Rect(x, y, width, height)?.Value);
}
