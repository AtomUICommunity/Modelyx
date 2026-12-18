using Modeling.Application.Diff;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Transform;

/// <summary>物理表属于模型，图纸只持有该业务视图中出现的符号。</summary>
public static class PhysicalDiagramProjection
{
    internal static bool Project(ModelDocument model, Dictionary<string, Table> byEntity)
    {
        bool conceptual = model.FindDiagram(model.DefaultDiagramId ?? "")?.Kind switch
        {
            DiagramKind.LogicalEr => false,
            DiagramKind.ConceptualEr => true,
            _ => model.Kind == ModelKind.Conceptual
        };
        var kind = conceptual ? DiagramKind.ConceptualEr : DiagramKind.LogicalEr;
        var sources = model.Diagrams.Where(d => d.Kind == kind).ToList();
        if (sources.Count == 0) return false;
        var lookup = new Dictionary<string, Table>();
        foreach (var entity in model.LogicalEntities)
        {
            string? id = conceptual ? entity.SourceObjectId : entity.Id;
            if (id != null && byEntity.TryGetValue(entity.Id, out var table)) lookup[id] = table;
        }

        var views = new List<(Diagram Source, Diagram View)>();
        foreach (var source in sources)
        {
            var view = new Diagram
            {
                Name = source.Name, Code = source.Code, Description = source.Description,
                Annotations = source.Annotations.Select(n => n.Clone()).ToList(),
                PageSetup = source.PageSetup, PageOrigin = source.PageOrigin?.Clone(),
                DisplayPreferences = source.DisplayPreferences.Clone(),
                Zoom = source.Zoom, PanX = source.PanX, PanY = source.PanY
            };
            foreach (var node in source.NodeSymbols.OrderBy(n => n.Y).ThenBy(n => n.X))
            {
                if (!lookup.TryGetValue(node.ModelObjectId, out var table)) continue;
                Place(view, table, node.X, node.Y, node.Width, node.Height);
            }
            // 多对多关系拆出的中间表归入原关系所在的图纸。
            foreach (var edge in source.EdgeSymbols)
            {
                if (!lookup.TryGetValue(edge.ModelRelationId, out var join) || view.TableSymbols.Any(s => s.TableId == join.Id)) continue;
                var ends = source.NodeSymbols.Where(n => n.Id == edge.SourceNodeSymbolId || n.Id == edge.TargetNodeSymbolId).ToList();
                if (ends.Count == 2) Place(view, join, ends.Average(n => n.X), ends.Average(n => n.Y), 320, 140);
            }
            views.Add((source, view));
        }
        if (!views.Any(v => v.View.TableSymbols.Count > 0)) return false;
        var active = model.DefaultDiagramId;
        var existing = model.Diagrams.Where(d => d.Kind == DiagramKind.PhysicalEr).ToList();
        foreach (var (source, view) in views)
        {
            var target = existing.FirstOrDefault(d => d.Name == view.Name);
            if (target == null)
            {
                target = view;
                model.Diagrams.Add(target);
            }
            else
            {
                existing.Remove(target);
                AppendSymbols(model, target, view);
            }
            Connect(model, target);
            if (source.Id == active || !model.Diagrams.Any(d => d.Kind == DiagramKind.PhysicalEr && d.Id == model.DefaultDiagramId))
                model.DefaultDiagramId = target.Id;
        }
        return true;
    }

    private static void Place(Diagram diagram, Table table, double x, double y, double width, double height)
    {
        width = Math.Max(300, width);
        height = Math.Max(height, Math.Max(140, 56 + table.Columns.Count * 24));
        // 审计列、外键列会增加表高，只下移与已有符号发生碰撞的表。
        foreach (var other in diagram.TableSymbols.OrderBy(s => s.Y))
            if (x < other.X + other.Width && other.X < x + width && y < other.Y + other.Height && other.Y < y + height)
                y = other.Y + other.Height + 40;
        diagram.TableSymbols.Add(new TableSymbol
        {
            TableId = table.Id, X = x, Y = y, Width = width, Height = height, AccentColor = "#722ED1"
        });
    }

    private static void Connect(ModelDocument model, Diagram view)
    {
        var symbols = view.TableSymbols.ToLookup(s => s.TableId);
        foreach (var fk in model.ForeignKeys)
        {
            if (symbols[fk.ChildTableId].FirstOrDefault() is not { } child ||
                symbols[fk.ParentTableId].FirstOrDefault() is not { } parent ||
                view.ForeignKeySymbols.Any(s => s.ForeignKeyId == fk.Id)) continue;
            view.ForeignKeySymbols.Add(new ForeignKeySymbol
            {
                ForeignKeyId = fk.Id, SourceTableSymbolId = child.Id, TargetTableSymbolId = parent.Id
            });
        }
    }

    private static void AppendSymbols(ModelDocument doc, Diagram target, Diagram source)
    {
        var present = target.TableSymbols.Select(s => s.TableId).ToHashSet();
        foreach (var symbol in source.TableSymbols)
            if (!present.Contains(symbol.TableId) && doc.FindTable(symbol.TableId) is { } table)
                Place(target, table, symbol.X, symbol.Y, symbol.Width, symbol.Height);
    }

    /// <summary>更新旧 PDM 时只补充缺失的图纸和符号，已排好的表不移动。</summary>
    public static void Merge(ModelDocument proposal, ModelDocument generated, Dictionary<string, Table>? mapped = null)
    {
        foreach (var diagram in generated.Diagrams.Where(d => d.Kind == DiagramKind.PhysicalEr))
        {
            var view = diagram.Clone();
            view.ForeignKeySymbols.Clear();
            if (mapped != null)
                foreach (var symbol in view.TableSymbols) symbol.TableId = mapped[symbol.TableId].Id;
            var existing = proposal.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.PhysicalEr && d.Name == view.Name);
            if (existing == null) proposal.Diagrams.Add(view);
            else AppendSymbols(proposal, existing, view);
            Connect(proposal, existing ?? view);
        }
    }

    public static void AddDiagramChanges(ModelDiffResult diff, ModelDocument current, ModelDocument proposal)
    {
        foreach (var item in diff.Items.Where(i => i.IncomingTable != null)) item.UseSourceDiagrams = true;
        foreach (var view in proposal.Diagrams.Where(d => d.Kind == DiagramKind.PhysicalEr))
        {
            var existing = current.Diagrams.FirstOrDefault(d => d.Id == view.Id);
            int count = view.TableSymbols.Count - (existing?.TableSymbols.Count ?? 0);
            if (existing != null && count <= 0) continue;
            diff.Items.Add(new ModelDiffItem
            {
                ObjectKind = "Diagram", Title = $"物理图 · {view.Name}", IsSelected = true,
                ChangeKind = existing == null ? DiffChangeKind.Added : DiffChangeKind.Modified,
                Summary = $"补充 {count} 个表符号，保留已有布局",
                ApplyObject = doc =>
                {
                    var target = doc.Diagrams.FirstOrDefault(d => d.Id == view.Id);
                    if (target == null)
                    {
                        target = view.Clone();
                        target.TableSymbols.RemoveAll(s => doc.FindTable(s.TableId) == null);
                        target.ForeignKeySymbols.Clear();
                        if (target.TableSymbols.Count == 0 && view.TableSymbols.Count != 0) return;
                        doc.Diagrams.Add(target);
                    }
                    else AppendSymbols(doc, target, view);
                    Connect(doc, target);
                }
            });
        }
    }
}
