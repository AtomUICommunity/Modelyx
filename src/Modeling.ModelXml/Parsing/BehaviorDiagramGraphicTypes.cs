using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

/// <summary>业务流程图、UML 类图可共用的自由图形和图纸注释种类。</summary>
internal static class BehaviorDiagramGraphicTypes
{
    private static readonly (string Symbol, DiagramAnnotationKind Kind)[] Types =
    [
        ("TitleSymbol", DiagramAnnotationKind.TitleBlock), ("PackageSymbol", DiagramAnnotationKind.PackageBox),
        ("TextSymbol", DiagramAnnotationKind.FreeText), ("NoteSymbol", DiagramAnnotationKind.Note),
        ("FileObjectSymbol", DiagramAnnotationKind.FileObject), ("ExtendedObjectSymbol", DiagramAnnotationKind.ExtendedObject),
        ("RectangleSymbol", DiagramAnnotationKind.Rectangle), ("RoundRectangleSymbol", DiagramAnnotationKind.RoundedRectangle),
        ("EllipseSymbol", DiagramAnnotationKind.Ellipse), ("LineSymbol", DiagramAnnotationKind.Line),
        ("ArcSymbol", DiagramAnnotationKind.Arc), ("PolylineSymbol", DiagramAnnotationKind.Polyline)
    ];

    internal static DiagramAnnotationKind? Read(string name)
    {
        foreach (var type in Types) if (type.Symbol == name) return type.Kind;
        return null;
    }

    internal static string? Write(DiagramAnnotationKind kind) => Types.FirstOrDefault(type => type.Kind == kind).Symbol;
}
