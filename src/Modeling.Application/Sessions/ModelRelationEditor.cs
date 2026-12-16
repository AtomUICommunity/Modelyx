using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.EnterpriseArchitecture;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Shared;

namespace Modeling.Application.Sessions;

/// <summary>按实际关系标识定位跨模型对象，并在同一个会话编辑操作中更新每张图的标签和端点基数。</summary>
public static class ModelRelationEditor
{
    /// <summary>图符的端点标识与该关系的语义端点独立，请用 ModelRelationId 查询。</summary>
    public static object? Find(ModelDocument doc, string id) =>
        (object?)doc.ForeignKeys.FirstOrDefault(r => r.Id == id)
        ?? (object?)doc.ConceptualRelationships.FirstOrDefault(r => r.Id == id)
        ?? (object?)doc.LogicalRelationships.FirstOrDefault(r => r.Id == id)
        ?? (object?)doc.BpmFlows.FirstOrDefault(r => r.Id == id)
        ?? (object?)doc.OomRelationships.FirstOrDefault(r => r.Id == id)
        ?? (object?)doc.ConceptualInheritances.FirstOrDefault(r => r.Id == id)
        ?? (object?)doc.LogicalInheritances.FirstOrDefault(r => r.Id == id)
        ?? (object?)doc.DmmFlows.FirstOrDefault(r => r.Id == id)
        ?? (object?)doc.EamLinks.FirstOrDefault(r => r.Id == id)
        ?? doc.ProjectDependencies.FirstOrDefault(r => r.Id == id);

    /// <summary>更新实际发生变更的图示内容。保留自定义标签、未改动的字段、折点以及反向绘制的端点。</summary>
    public static void RefreshSymbols(ModelDocument doc, string id, object previous, object revised)
    {
        var old = Presentation(previous);
        var value = Presentation(revised);
        if (old == value && previous is not (ConceptualInheritance or LogicalInheritance)) return;
        string? newInhParentId = revised switch
        {
            ConceptualInheritance ci when previous is ConceptualInheritance prevCi && !string.Equals(ci.ParentEntityId, prevCi.ParentEntityId, StringComparison.Ordinal) => ci.ParentEntityId,
            LogicalInheritance li when previous is LogicalInheritance prevLi && !string.Equals(li.ParentEntityId, prevLi.ParentEntityId, StringComparison.Ordinal) => li.ParentEntityId,
            _ => null
        };
        if (old == value && newInhParentId is null) return;
        foreach (var d in doc.Diagrams)
        {
            foreach (var edge in d.EdgeSymbols.Where(e => e.ModelRelationId == id))
            {
                if (newInhParentId is not null && edge.StyleKind == "Inheritance")
                {
                    DiagramNodeSymbol? newParentSym = d.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, newInhParentId, StringComparison.Ordinal));
                    if (newParentSym is not null)
                    {
                        edge.TargetNodeSymbolId = newParentSym.Id;
                        edge.SourceAnchor = null;
                        edge.TargetAnchor = null;
                        edge.BendPoints.Clear();
                    }
                }
                if (old.Label != value.Label && edge.StyleKind != "InheritanceLink") edge.Label = value.Label;
                if (old.Style != value.Style && value.Style != null) edge.StyleKind = value.Style;
                if (old.FromCard == value.FromCard && old.ToCard == value.ToCard) continue;
                var source = d.NodeSymbols.FirstOrDefault(s => s.Id == edge.SourceNodeSymbolId)?.ModelObjectId;
                var target = d.NodeSymbols.FirstOrDefault(s => s.Id == edge.TargetNodeSymbolId)?.ModelObjectId;
                bool selfReversed = value.From == value.To && old.FromCard != old.ToCard && edge.SourceCardinality == old.ToCard && edge.TargetCardinality == old.FromCard;
                if (source == value.From && target == value.To && !selfReversed)
                    (edge.SourceCardinality, edge.TargetCardinality) = (value.FromCard, value.ToCard);
                else if (source == value.To && target == value.From)
                    (edge.SourceCardinality, edge.TargetCardinality) = (value.ToCard, value.FromCard);
            }
        }
    }

    private static (string Label, string? Style, string? From, string? To, string FromCard, string ToCard) Presentation(object relation) => relation switch
    {
        ConceptualRelationship c => (c.DisplayName, c.IsManyToMany ? "CdmManyToMany" : "CdmRelation",
            c.EntityOneId, c.EntityTwoId, Cardinality(c.TwoToOneCardinality), Cardinality(c.OneToTwoCardinality)),
        LogicalRelationship l => (l.DisplayName, null, l.ChildEntityId, l.ParentEntityId, Cardinality(l.ChildCardinality), Cardinality(l.ParentCardinality)),
        OomRelationship r => (r.Kind switch { OomRelationKind.Include => ("«include» " + r.Name).TrimEnd(),
            OomRelationKind.Extend => ("«extend» " + r.Name).TrimEnd(), _ => r.Name },
            null, r.SourceClassifierId, r.TargetClassifierId, r.SourceMultiplicity, r.TargetMultiplicity),
        BpmFlow f => (f.Label, null, null, null, "", ""), DmmFlow f => (f.Label, null, null, null, "", ""),
        EamLink e => (e.Name, null, null, null, "", ""), ProjectDependencyLink p => (p.DependencyType, null, null, null, "", ""),
        ConceptualInheritance i => (i.Name, null, null, null, "", ""), LogicalInheritance i => (i.Name, null, null, null, "", ""),
        _ => ("", null, null, null, "", "")
    };

    public static string Cardinality(CardinalityKind value) => value switch
    {
        CardinalityKind.ExactlyOne => "1..1", CardinalityKind.ZeroOrOne => "0..1", CardinalityKind.OneOrMany => "1..*", _ => "0..*"
    };
}
