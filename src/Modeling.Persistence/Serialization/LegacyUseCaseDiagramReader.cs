using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.ObjectOriented;

namespace Modeling.Persistence.Serialization;

/// <summary>旧工程将参与者/用例存成 UML.Behavior 占位类、关系只存为图符。从原有图纸补全对象语义和稳定引用。</summary>
internal static class LegacyUseCaseDiagramReader
{
    internal static void Restore(ModelDocument document, Diagram diagram)
    {
        if (diagram.Kind != DiagramKind.UmlUseCase) return;
        var symbols = new Dictionary<string, DiagramNodeSymbol>(StringComparer.Ordinal);
        foreach (var symbol in diagram.NodeSymbols)
        {
            if (!string.IsNullOrEmpty(symbol.Id)) symbols.TryAdd(symbol.Id, symbol);
            var obj = document.FindOomClassifier(symbol.ModelObjectId);
            if (obj is not { Kind: OomClassifierKind.Class, Namespace: "UML.Behavior" }) continue;
            if (symbol.Kind == DiagramSymbolKind.UmlActor) obj.Kind = OomClassifierKind.Actor;
            if (symbol.Kind == DiagramSymbolKind.UmlUseCase) obj.Kind = OomClassifierKind.UseCase;
        }
        foreach (var edge in diagram.EdgeSymbols)
        {
            if (string.IsNullOrEmpty(edge.ModelRelationId) || document.OomRelationships.Any(r => r.Id == edge.ModelRelationId)
                || string.IsNullOrEmpty(edge.SourceNodeSymbolId) || string.IsNullOrEmpty(edge.TargetNodeSymbolId)
                || !symbols.TryGetValue(edge.SourceNodeSymbolId, out var from) || !symbols.TryGetValue(edge.TargetNodeSymbolId, out var to)) continue;
            if (document.FindOomClassifier(from.ModelObjectId) == null || document.FindOomClassifier(to.ModelObjectId) == null) continue;
            OomRelationKind? kind = (from.Kind, to.Kind) switch
            {
                (DiagramSymbolKind.UmlActor, DiagramSymbolKind.UmlUseCase) or (DiagramSymbolKind.UmlUseCase, DiagramSymbolKind.UmlActor)
                    => OomRelationKind.UseCaseAssociation,
                (DiagramSymbolKind.UmlUseCase, DiagramSymbolKind.UmlUseCase) => edge.StyleKind switch
                {
                    "UmlInclude" => OomRelationKind.Include, "UmlExtend" => OomRelationKind.Extend, _ => OomRelationKind.Dependency
                },
                _ => null
            };
            if (kind == null) continue;
            document.OomRelationships.Add(new OomRelationship { Id = edge.ModelRelationId, Kind = kind.Value, Name = edge.Label,
                PackageId = diagram.PackageId, SourceClassifierId = from.ModelObjectId, TargetClassifierId = to.ModelObjectId });
            edge.StyleKind = "Uml" + kind.Value;
        }
    }
}
