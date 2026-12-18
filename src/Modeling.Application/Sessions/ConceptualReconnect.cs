using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;

namespace Modeling.Application.Sessions;

/// <summary>概念关系绑定两个实体角色，不需要物理键或外键列映射。</summary>
public sealed class ConceptualReconnect
{
    internal ModelDocument Snapshot { get; }
    internal string DiagramId { get; }
    internal string EdgeId { get; }
    internal bool MoveSource { get; }
    internal string DestinationId { get; }
    internal string OneSymbolId { get; }
    internal string TwoSymbolId { get; }
    public ConceptualRelationship Original { get; }
    public ConceptualEntity One { get; }
    public ConceptualEntity Two { get; }

    public ConceptualReconnect(ModelDocument doc, string diagramId, string edgeId, bool moveSource, string destinationId)
    {
        Snapshot = doc;
        DiagramId = diagramId;
        EdgeId = edgeId;
        MoveSource = moveSource;
        DestinationId = destinationId;
        if (doc.FindDiagram(diagramId) is not { Kind: DiagramKind.ConceptualEr } diagram)
            throw new InvalidOperationException("请在概念模型图纸上改接关系。");
        var edge = diagram.EdgeSymbols.SingleOrDefault(e => e.Id == edgeId);
        if (edge == null || string.IsNullOrWhiteSpace(edge.ModelRelationId))
            throw new InvalidOperationException("找不到原关系连线。");
        Original = doc.ConceptualRelationships.SingleOrDefault(r => r.Id == edge.ModelRelationId)
            ?? throw new InvalidOperationException("找不到原概念关系。");

        ConceptualEntity Resolve(string id)
        {
            var symbol = diagram.NodeSymbols.SingleOrDefault(s => s.Id == id);
            if (symbol?.Kind != DiagramSymbolKind.ConceptualEntity ||
                doc.FindConceptualEntity(symbol.ModelObjectId) is not { } entity)
                throw new InvalidOperationException("请连接当前图纸上的概念实体。");
            return entity;
        }

        var source = Resolve(edge.SourceNodeSymbolId);
        var target = Resolve(edge.TargetNodeSymbolId);
        var destination = Resolve(destinationId);
        if (ErCardinality.Resolve(doc, diagram, edge) == null)
            throw new InvalidOperationException("原连线与概念关系两端不一致。");
        if (destination.Id == source.Id || destination.Id == target.Id)
            throw new InvalidOperationException("请将端点拖到另一实体。");

        // 导入的图符可能反向绘制。按角色替换实体，自关联沿用 Entity1 起笔约定。
        bool sourceIsOne = source.Id == Original.EntityOneId;
        var from = moveSource ? destination : source;
        var to = moveSource ? target : destination;
        One = sourceIsOne ? from : to;
        Two = sourceIsOne ? to : from;
        var start = moveSource ? destinationId : edge.SourceNodeSymbolId;
        var end = moveSource ? edge.TargetNodeSymbolId : destinationId;
        OneSymbolId = sourceIsOne ? start : end;
        TwoSymbolId = sourceIsOne ? end : start;
    }
}

public sealed partial class DocumentSession
{
    public string ReconnectConceptualRelationship(ConceptualReconnect plan, bool deleteSharedNotes)
    {
        if (!ReferenceEquals(plan.Snapshot, Document))
            throw new InvalidOperationException("模型已变更，请取消并重新拖动。");
        var edge = new DiagramEdgeSymbol();
        ExecuteEdit("改接概念关系", doc =>
        {
            var current = new ConceptualReconnect(doc, plan.DiagramId, plan.EdgeId, plan.MoveSource, plan.DestinationId);
            var relation = current.Original.Clone();
            relation.Id = Guid.NewGuid().ToString("N");
            relation.SourceObjectId = null;
            relation.Comment = "";
            relation.EntityOneId = current.One.Id;
            relation.EntityTwoId = current.Two.Id;
            relation.DisplayName = $"{current.One.DisplayName}→{current.Two.DisplayName}";
            int number = doc.ConceptualRelationships.Count + 1;
            do relation.Code = $"REL_{number++}";
            while (doc.ConceptualRelationships.Any(r => string.Equals(r.Code, relation.Code, StringComparison.OrdinalIgnoreCase)));

            edge.ModelRelationId = relation.Id;
            edge.SourceNodeSymbolId = current.OneSymbolId;
            edge.TargetNodeSymbolId = current.TwoSymbolId;
            edge.StyleKind = relation.IsManyToMany ? "CdmManyToMany" : "CdmRelation";
            edge.Label = relation.DisplayName;
            edge.SourceCardinality = ModelRelationEditor.Cardinality(relation.TwoToOneCardinality);
            edge.TargetCardinality = ModelRelationEditor.Cardinality(relation.OneToTwoCardinality);

            doc.ConceptualRelationships.Remove(current.Original);
            RemoveRelationSymbols(doc, current.Original.Id, deleteSharedNotes);
            doc.ConceptualRelationships.Add(relation);
            doc.FindDiagram(plan.DiagramId)!.EdgeSymbols.Add(edge);
        });
        return edge.Id;
    }
}
