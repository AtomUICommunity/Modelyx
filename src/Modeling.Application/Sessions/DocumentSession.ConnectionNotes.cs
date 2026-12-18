using Modeling.Domain.Diagrams;

namespace Modeling.Application.Sessions;

public readonly record struct ConnectionImpact(int Diagrams, int Exclusive, int Shared);

public sealed partial class DocumentSession
{
    private static HashSet<string> AttachedConnections(Diagram sheet, string symbolId) =>
        sheet.ForeignKeySymbols.Where(e => e.SourceTableSymbolId == symbolId || e.TargetTableSymbolId == symbolId)
            .Select(e => e.Id).Concat(sheet.EdgeSymbols.Where(e => e.SourceNodeSymbolId == symbolId ||
                e.TargetNodeSymbolId == symbolId).Select(e => e.Id)).ToHashSet();

    private static (HashSet<string> Exclusive, HashSet<string> Shared) ConnectionNotes(Diagram diagram, HashSet<string> connections)
    {
        HashSet<string> linked = [], other = [];
        foreach (var link in diagram.NoteLinks)
        {
            if (connections.Contains(link.SourceId)) linked.Add(link.TargetId);
            else if (connections.Contains(link.TargetId)) linked.Add(link.SourceId);
            else
            {
                other.Add(link.SourceId);
                other.Add(link.TargetId);
            }
        }
        linked.IntersectWith(diagram.Annotations.Where(a => a.Kind == DiagramAnnotationKind.Note).Select(a => a.Id));
        other.IntersectWith(linked);
        linked.ExceptWith(other);
        return (linked, other);
    }

    private static void RemoveConnectionNotes(Diagram diagram, HashSet<string> connections, bool deleteSharedNotes)
    {
        if (connections.Count == 0) return;
        var (remove, shared) = ConnectionNotes(diagram, connections);
        if (deleteSharedNotes) remove.UnionWith(shared);
        diagram.Annotations.RemoveAll(a => remove.Contains(a.Id));
        diagram.NoteLinks.RemoveAll(l => connections.Contains(l.SourceId) || connections.Contains(l.TargetId)
            || remove.Contains(l.SourceId) || remove.Contains(l.TargetId));
    }

    /// <summary>以本次一起移除的全部图符为单位判断独占，跨图统计时分别计算各图的链接。</summary>
    public ConnectionImpact AnalyzeConnectionRemoval(string? diagramId, string targetId, bool onlyHere = false)
    {
        var current = diagramId == null ? null : Document.FindDiagram(diagramId);
        var fk = current?.ForeignKeySymbols.FirstOrDefault(s => s.Id == targetId || s.ForeignKeyId == targetId);
        var edge = current?.EdgeSymbols.FirstOrDefault(e => e.Id == targetId || e.ModelRelationId == targetId);
        string? keyId = fk?.ForeignKeyId ?? Document.FindForeignKey(targetId)?.Id;
        var tableKeys = Document.FindTable(targetId) is null ? null :
            Document.ForeignKeys.Where(f => f.ChildTableId == targetId || f.ParentTableId == targetId).Select(f => f.Id).ToHashSet();
        string? branch = null;
        if (edge is { StyleKind: "InheritanceLink" } && edge.Id == targetId &&
            (Document.ConceptualInheritances.FirstOrDefault(i => i.Id == edge.ModelRelationId)?.ChildEntityIds.Count ??
             Document.LogicalInheritances.FirstOrDefault(i => i.Id == edge.ModelRelationId)?.ChildEntityIds.Count) != 1)
            branch = current!.NodeSymbols.FirstOrDefault(n => n.Id == edge.SourceNodeSymbolId)?.ModelObjectId;

        int sheets = 0, exclusive = 0, shared = 0;
        foreach (var sheet in Document.Diagrams)
        {
            HashSet<string> removed;
            if (onlyHere && (fk?.Id ?? edge?.Id) is { } symbol)
            {
                if (sheet != current) continue;
                removed = [symbol];
            }
            else if (keyId != null || tableKeys != null)
                removed = sheet.ForeignKeySymbols.Where(s => s.ForeignKeyId == keyId || tableKeys?.Contains(s.ForeignKeyId) == true)
                    .Select(s => s.Id).ToHashSet();
            else if (edge != null)
            {
                if (current!.Kind == DiagramKind.BusinessProcess || string.IsNullOrEmpty(edge.ModelRelationId))
                {
                    if (sheet != current) continue;
                    removed = [edge.Id];
                }
                else removed = sheet.EdgeSymbols.Where(e => e.ModelRelationId == edge.ModelRelationId &&
                    (branch == null || sheet.NodeSymbols.Any(n => n.Id == e.SourceNodeSymbolId && n.ModelObjectId == branch)))
                    .Select(e => e.Id).ToHashSet();
            }
            else if (sheet == current) removed = AttachedConnections(sheet, targetId);
            else continue;
            if (removed.Count == 0) continue;
            var notes = ConnectionNotes(sheet, removed);
            sheets++;
            exclusive += notes.Exclusive.Count;
            shared += notes.Shared.Count;
        }
        return new(sheets, exclusive, shared);
    }
}
