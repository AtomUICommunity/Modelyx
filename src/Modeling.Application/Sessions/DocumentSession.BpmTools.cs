using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Diagrams;

namespace Modeling.Application.Sessions;

public sealed partial class DocumentSession
{
    /// <summary>按当前图纸的拥有者创建 BPMN 对象和图符。边界事件必须点击真实活动，快捷方式必须已选择本地目标。</summary>
    public string? PlaceBpmNotationNode(string diagramId, BpmNodeKind kind, double x, double y, string? shortcutTargetId = null)
    {
        if (Document.FindDiagram(diagramId) is not { Kind: DiagramKind.BusinessProcess } diagram) return null;
        var target = shortcutTargetId == null ? null : Document.FindBpmNode(shortcutTargetId);
        DiagramNodeSymbol? hostSymbol = null;
        if (kind == BpmNodeKind.BoundaryEvent)
        {
            hostSymbol = diagram.NodeSymbols.LastOrDefault(s => x >= s.X && x <= s.X + s.Width && y >= s.Y && y <= s.Y + s.Height &&
                Document.FindBpmNode(s.ModelObjectId)?.Kind is BpmNodeKind.Process or BpmNodeKind.SubProcess or BpmNodeKind.ChoreographyTask);
            if (hostSymbol == null) return null;
        }
        if (kind == BpmNodeKind.ProcessShortcut && target?.Kind is not (BpmNodeKind.Process or BpmNodeKind.SubProcess)) return null;

        (string title, string prefix, DiagramSymbolKind shape, string native, double width, double height) = kind switch
        {
            BpmNodeKind.Variable => ("数据对象", "DataObject", DiagramSymbolKind.BpmVariable, "VariableSymbol", 60, 76),
            BpmNodeKind.FileObject => ("文件", "File", DiagramSymbolKind.BpmFileObject, "FileObjectSymbol", 56, 64),
            BpmNodeKind.ExtendedObject => ("扩展对象", "ExtendedObject", DiagramSymbolKind.BpmExtendedObject, "ExtendedObjectSymbol", 150, 52),
            BpmNodeKind.MessageFormat => ("消息格式", "Message", DiagramSymbolKind.BpmMessageFormat,
                diagram.BpmDiagramType == "ChoreographyDiagram" ? "FormatChoreographyDiagramSymbol" : "FormatSymbol", 68, 44),
            BpmNodeKind.ConversationNode => ("会话", "Conversation", DiagramSymbolKind.BpmConversationNode, "ConversationNodeSymbol", 104, 70),
            BpmNodeKind.ChoreographyTask => ("编排活动", "Choreography", DiagramSymbolKind.BpmChoreographyTask, "ChoreographyTaskSymbol", 156, 92),
            BpmNodeKind.BoundaryEvent => ("边界事件", "BoundaryEvent", DiagramSymbolKind.BpmBoundaryEvent, "BoundaryEventSymbol", 34, 34),
            BpmNodeKind.ProcessShortcut => (target!.Name, "Shortcut", DiagramSymbolKind.BpmProcessShortcut, "ProcessSymbol", 168, 68),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        int index = NextBpmCode(prefix, Document.BpmNodes.Select(n => n.Code));
        var node = new BpmNode
        {
            Kind = kind, Name = kind == BpmNodeKind.ProcessShortcut ? title : $"{title}_{index}", Code = $"{prefix}_{index}",
            OwnerId = diagram.BpmOwnerId,
            Stereotype = kind switch { BpmNodeKind.Variable => "Data Object", BpmNodeKind.BoundaryEvent => "Timer", _ => null },
            ShortcutTargetId = kind == BpmNodeKind.ProcessShortcut ? target!.Id : null,
            ShortcutTargetClassId = kind == BpmNodeKind.ProcessShortcut ? "D26E3D74-15C6-47FA-B2A6-47D6D330CECE" : null
        };
        var symbol = new DiagramNodeSymbol
        {
            ModelObjectId = node.Id, Kind = shape, X = x, Y = y, Width = width, Height = height,
            NativeSymbolType = native, ParentSymbolId = hostSymbol?.Id
        };
        if (hostSymbol != null) PinToBoundary(hostSymbol, symbol, x, y);
        ExecuteEdit($"放置{title}", doc =>
        {
            doc.BpmNodes.Add(node);
            doc.FindDiagram(diagramId)!.NodeSymbols.Add(symbol);
        });
        return node.Id;
    }

    /// <summary>创建可被编排或消息引用的组织单元，并在当前图纸独立放置参与者图符。</summary>
    public string? PlaceBpmParticipant(string diagramId, double x, double y)
    {
        if (Document.FindDiagram(diagramId) is not { Kind: DiagramKind.BusinessProcess } diagram) return null;
        int index = NextBpmCode("Participant", Document.BpmLanes.Select(l => l.Code));
        var lane = new BpmLane
        {
            Name = $"参与者_{index}", Code = $"Participant_{index}", Stereotype = "Participant", OwnerId = diagram.BpmOwnerId,
            X = x, Y = y, Width = 180, Height = 64
        };
        var symbol = new DiagramNodeSymbol
        {
            ModelObjectId = lane.Id, Kind = DiagramSymbolKind.BpmParticipant,
            NativeSymbolType = diagram.BpmDiagramType == "ConversationDiagram" ? "OrganizationUnitConversationDiagramSymbol" : "SwimpoolSymbol",
            X = x, Y = y, Width = lane.Width, Height = lane.Height
        };
        ExecuteEdit($"放置{lane.Name}", doc =>
        {
            doc.BpmLanes.Add(lane);
            doc.FindDiagram(diagramId)!.NodeSymbols.Add(symbol);
        });
        return lane.Id;
    }

    /// <summary>移动或缩放宿主后恢复事件在原边界上的相对位置；单独拖动事件时沿同一宿主的边界移动。</summary>
    private void PositionAttachedEvents(Diagram updated)
    {
        if (updated.Kind != DiagramKind.BusinessProcess || Document.FindDiagram(updated.Id) is not { } original) return;
        foreach (var shape in updated.NodeSymbols.Where(s => s.Kind == DiagramSymbolKind.BpmBoundaryEvent && s.ParentSymbolId != null))
        {
            var host = updated.NodeSymbols.FirstOrDefault(s => s.Id == shape.ParentSymbolId);
            var previousHost = original.NodeSymbols.FirstOrDefault(s => s.Id == shape.ParentSymbolId);
            var previous = original.NodeSymbols.FirstOrDefault(s => s.Id == shape.Id);
            if (host == null || previous == null || previousHost == null) continue;
            if (host.X != previousHost.X || host.Y != previousHost.Y || host.Width != previousHost.Width || host.Height != previousHost.Height)
            {
                double x = (previous.X + previous.Width / 2 - previousHost.X) / Math.Max(previousHost.Width, 1);
                double y = (previous.Y + previous.Height / 2 - previousHost.Y) / Math.Max(previousHost.Height, 1);
                PinToBoundary(host, shape, host.X + x * host.Width, host.Y + y * host.Height);
            }
            else if (shape.X != previous.X || shape.Y != previous.Y || shape.Width != previous.Width || shape.Height != previous.Height)
                PinToBoundary(host, shape, shape.X + shape.Width / 2, shape.Y + shape.Height / 2);
        }
    }

    /// <summary>移除当前图纸上的图符、嵌套图符及直连线，保留业务定义与其他图纸实例。</summary>
    private static void RemoveBpmDiagramSymbols(Diagram diagram, string rootId)
    {
        var children = diagram.NodeSymbols.ToLookup(s => s.ParentSymbolId, s => s.Id);
        var nestedEdges = diagram.EdgeSymbols.ToLookup(e => e.ParentSymbolId, e => e.Id);
        var outgoing = diagram.EdgeSymbols.ToLookup(e => e.SourceNodeSymbolId, e => e.Id);
        var incoming = diagram.EdgeSymbols.ToLookup(e => e.TargetNodeSymbolId, e => e.Id);
        var removed = new HashSet<string>(StringComparer.Ordinal) { rootId };
        var queue = new Queue<string>();
        queue.Enqueue(rootId);
        while (queue.TryDequeue(out var id))
        {
            foreach (var dependent in children[id].Concat(nestedEdges[id]).Concat(outgoing[id]).Concat(incoming[id]))
                if (removed.Add(dependent)) queue.Enqueue(dependent);
        }
        diagram.NodeSymbols.RemoveAll(s => removed.Contains(s.Id));
        diagram.EdgeSymbols.RemoveAll(e => removed.Contains(e.Id));
        diagram.NoteLinks.RemoveAll(l => removed.Contains(l.SourceId) || removed.Contains(l.TargetId));
    }

    /// <summary>将事件中心投影到离点击位置最近的活动边缘。</summary>
    private static void PinToBoundary(DiagramNodeSymbol host, DiagramNodeSymbol shape, double x, double y)
    {
        double dx = Math.Clamp(x - host.X, 0, host.Width), dy = Math.Clamp(y - host.Y, 0, host.Height);
        if (Math.Min(dx, host.Width - dx) < Math.Min(dy, host.Height - dy)) dx = dx < host.Width / 2 ? 0 : host.Width;
        else dy = dy < host.Height / 2 ? 0 : host.Height;
        shape.X = host.X + dx - shape.Width / 2;
        shape.Y = host.Y + dy - shape.Height / 2;
    }

    /// <summary>选择未使用的编号，避免删除后重新创建对象时使代码重复。</summary>
    private static int NextBpmCode(string prefix, IEnumerable<string> codes)
    {
        var used = codes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int index = 1;
        while (used.Contains($"{prefix}_{index}")) index++;
        return index;
    }

    /// <summary>数据对象只参与资源流，消息格式、组织及会话不能作为控制流节点。保留传统业务流程的拖线行为。</summary>
    private bool CanConnectBpmFlow(Diagram diagram, DiagramNodeSymbol source, DiagramNodeSymbol target, string tool)
    {
        if (diagram.Kind != DiagramKind.BusinessProcess || source.ModelObjectId == target.ModelObjectId) return false;
        var from = Document.FindBpmNode(source.ModelObjectId);
        var to = Document.FindBpmNode(target.ModelObjectId);
        if (from == null || to == null) return false;
        if (tool == "BpmExtendedDependency") return true;
        if (from.Kind is BpmNodeKind.FileObject or BpmNodeKind.ExtendedObject || to.Kind is BpmNodeKind.FileObject or BpmNodeKind.ExtendedObject) return false;
        if (from.Kind is BpmNodeKind.MessageFormat or BpmNodeKind.ConversationNode ||
            to.Kind is BpmNodeKind.MessageFormat or BpmNodeKind.ConversationNode) return false;
        if (from.Kind == BpmNodeKind.Variable || to.Kind == BpmNodeKind.Variable)
        {
            BpmNodeKind other = from.Kind == BpmNodeKind.Variable ? to.Kind : from.Kind;
            return tool == "BpmResourceFlow" && other is BpmNodeKind.Process or BpmNodeKind.SubProcess;
        }
        if (from.Kind == BpmNodeKind.BoundaryEvent)
            return tool == "BpmFlow" && diagram.NodeSymbols.Any(s => s.Id == source.ParentSymbolId &&
                Document.FindBpmNode(s.ModelObjectId)?.Kind is BpmNodeKind.Process or BpmNodeKind.SubProcess or BpmNodeKind.ChoreographyTask)
                && to.Kind is not (BpmNodeKind.BoundaryEvent or BpmNodeKind.StartEvent or BpmNodeKind.Resource);
        return to.Kind != BpmNodeKind.BoundaryEvent;
    }

    /// <summary>按源文件端点角色创建通信关系。会话连接始终存为参与者到会话，消息方向遵循发送方到接收方。</summary>
    private string? ConnectBpmCommunication(Diagram diagram, DiagramNodeSymbol source, DiagramNodeSymbol target, string tool)
    {
        if (diagram.Kind != DiagramKind.BusinessProcess || source.ModelObjectId == target.ModelObjectId) return null;
        bool IsParticipant(DiagramNodeSymbol s) => Document.BpmLanes.Any(l => l.Id == s.ModelObjectId &&
            (l.Stereotype is "Participant" or "Pool" || s.NativeSymbolType is "SwimpoolSymbol" or "OrganizationUnitConversationDiagramSymbol"));
        bool CanExchange(DiagramNodeSymbol s) => IsParticipant(s) || Document.FindBpmNode(s.ModelObjectId)?.Kind is
            BpmNodeKind.Process or BpmNodeKind.SubProcess or BpmNodeKind.ProcessShortcut;
        bool conversation = tool == "BpmConversationLink";
        if (conversation)
        {
            if (IsParticipant(target)) (source, target) = (target, source);
            if (!IsParticipant(source) || Document.FindBpmNode(target.ModelObjectId)?.Kind != BpmNodeKind.ConversationNode) return null;
            if (Document.BpmFlows.Any(f => f.Kind == BpmFlowKind.Conversation && f.SourceNodeId == source.ModelObjectId && f.TargetNodeId == target.ModelObjectId)) return null;
        }
        else
        {
            if (!CanExchange(source) || !CanExchange(target)) return null;
            var senderPool = CommunicationPool(diagram, source);
            if (senderPool != null && senderPool == CommunicationPool(diagram, target)) return null;
        }

        var flow = new BpmFlow
        {
            SourceNodeId = source.ModelObjectId, TargetNodeId = target.ModelObjectId, OwnerId = diagram.BpmOwnerId,
            Kind = conversation ? BpmFlowKind.Conversation : BpmFlowKind.Message,
            Stereotype = conversation ? null : "Message Flow", Label = conversation ? "会话连接" : "消息流"
        };
        ExecuteEdit($"建立{flow.Label}", doc =>
        {
            doc.BpmFlows.Add(flow);
            doc.FindDiagram(diagram.Id)!.EdgeSymbols.Add(new DiagramEdgeSymbol
            {
                ModelRelationId = flow.Id, SourceNodeSymbolId = source.Id, TargetNodeSymbolId = target.Id,
                StyleKind = tool, Label = flow.Label, NativeSymbolType = conversation ? "ConversationLinkSymbol" : "FlowSymbol"
            });
        });
        return flow.Id;
    }

    /// <summary>从实际泳池或父图符推导所属参与方，只在两侧确知为同一参与方时拒绝池内消息流。</summary>
    private string? CommunicationPool(Diagram diagram, DiagramNodeSymbol shape)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (DiagramNodeSymbol? current = shape; current != null && seen.Add(current.Id);
             current = diagram.NodeSymbols.FirstOrDefault(s => s.Id == current.ParentSymbolId))
        {
            if (current.NativeSymbolType is "SwimpoolSymbol" or "OrganizationUnitConversationDiagramSymbol") return current.ModelObjectId;
            if (Document.BpmLanes.Any(l => l.Id == current.ModelObjectId && l.Stereotype is "Pool" or "Participant")) return current.ModelObjectId;
        }
        string? laneId = Document.FindBpmNode(shape.ModelObjectId)?.LaneId;
        return Document.BpmLanes.FirstOrDefault(l => l.Id == laneId && l.Stereotype is "Pool" or "Participant")?.Id;
    }
}
