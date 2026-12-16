using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

/// <summary>源文件 BPM 对象及其直接拥有集合、默认图符的双向映射。</summary>
internal sealed record BpmObjectDefinition(BpmNodeKind Kind, string Type, string Collection, DiagramSymbolKind SymbolKind, string SymbolType)
{
    /// <summary>只复制原生表现属性；对象引用、填色和矩形由图纸的可编辑状态独立生成。</summary>
    internal static readonly string[] AppearanceAttributes =
    [
        "IconMode", "EmptyAreaSize", "LineColor", "ShadowColor", "FontList", "CustomPictureType",
        "CustomTextMode", "CustomPictureID", "KeepAspect", "KeepCenter", "BrushStyle", "GradientFillMode", "GradientEndColor"
    ];

    internal static readonly BpmObjectDefinition[] All =
    [
        new(BpmNodeKind.Process, "Process", "Processes", DiagramSymbolKind.BpmProcess, "ProcessSymbol"),
        new(BpmNodeKind.SubProcess, "Process", "Processes", DiagramSymbolKind.BpmSubProcess, "ProcessSymbol"),
        new(BpmNodeKind.StartEvent, "ProcessStart", "ProcessStarts", DiagramSymbolKind.BpmStart, "StartSymbol"),
        new(BpmNodeKind.EndEvent, "ProcessEnd", "ProcessEnds", DiagramSymbolKind.BpmEnd, "EndSymbol"),
        new(BpmNodeKind.Decision, "Decision", "ProcessDecisions", DiagramSymbolKind.BpmDecision, "DecisionSymbol"),
        new(BpmNodeKind.Synchronization, "Synchronization", "Synchronizations", DiagramSymbolKind.BpmSynchronization, "SynchronizationSymbol"),
        new(BpmNodeKind.Resource, "Resource", "Resources", DiagramSymbolKind.BpmResource, "ResourceSymbol"),
        new(BpmNodeKind.Variable, "Variable", "Variables", DiagramSymbolKind.BpmVariable, "VariableSymbol"),
        new(BpmNodeKind.BoundaryEvent, "Event", "Events", DiagramSymbolKind.BpmBoundaryEvent, "BoundaryEventSymbol"),
        new(BpmNodeKind.MessageFormat, "MessageFormat", "MessageFormats", DiagramSymbolKind.BpmMessageFormat, "FormatSymbol"),
        new(BpmNodeKind.ChoreographyTask, "ChoreographyTask", "ChoreographyTasks", DiagramSymbolKind.BpmChoreographyTask, "ChoreographyTaskSymbol"),
        new(BpmNodeKind.ConversationNode, "ConversationNode", "ConversationNodes", DiagramSymbolKind.BpmConversationNode, "ConversationNodeSymbol"),
        new(BpmNodeKind.ProcessShortcut, "Shortcut", "Processes", DiagramSymbolKind.BpmProcessShortcut, "ProcessSymbol"),
        new(BpmNodeKind.FileObject, "FileObject", "Files", DiagramSymbolKind.BpmFileObject, "FileObjectSymbol"),
        new(BpmNodeKind.ExtendedObject, "ExtendedObject", "ExtendedObjects", DiagramSymbolKind.BpmExtendedObject, "ExtendedObjectSymbol")
    ];
}
