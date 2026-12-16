using System.Xml.Linq;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

internal sealed partial class BehaviorModelXmlReader
{
    /// <summary>包、分解活动和会话在显式集合内拥有成员，成员可用 Ref 或内联定义表示。</summary>
    private readonly Dictionary<string, string> _bpmOwners = new(StringComparer.Ordinal);
    private static readonly HashSet<string> BpmOwnedCollections = BpmObjectDefinition.All.Select(x => x.Collection).Concat(["Packages", "OrganizationUnits", "Flows", "ResourceFlows", "ConversationLinks", "BusinessProcessDiagrams", "ChoreographyDiagram", "ChoreographyDiagrams", "ConversationDiagram", "ConversationDiagrams", "ProcessServiceDiagram", "ProcessServiceDiagrams"]).ToHashSet(StringComparer.Ordinal);
    /// <summary>取引用指向对象的业务标识，保留用于表单或再次导出的原生关系。</summary>
    private string? BpmTarget(XElement e, string role) => Ref(e, role) is { } id && _definitions.TryGetValue(id, out var target) ? Stable(target) : null;
    /// <summary>嵌在流上的消息标签、活动的边界事件和多层泳道皆保留直接父图符。</summary>
    private static string? BpmParentSymbol(XElement symbol) => symbol.Parent?.Parent is { } parent && parent.Name.Namespace == O && parent.Name.LocalName.EndsWith("Symbol", StringComparison.Ordinal) && parent.Attribute("Id") != null ? Stable(parent) : null;
    /// <summary>泳道与池可在每张图上有各自布局且可作为消息端点。源文件布局分组本身没有业务对象。</summary>
    private bool ReadBpmParticipantOrGroup(XElement symbol, string? target, (double X, double Y, double Width, double Height) rect, Diagram diagram, Dictionary<string, DiagramNodeSymbol> local)
    {
        bool group = symbol.Name == O + "SwimlaneSubGroupSymbol" || symbol.Name == O + "SwimlaneGroupSymbol";
        if (!group && (target == null || !_lanes.ContainsKey(target)))
            return false;
        string laneId = group ? "" : _lanes[target!];
        if (!group)
        {
            var lane = _doc.BpmLanes.First(l => l.Id == laneId);
            (lane.X, lane.Y, lane.Width, lane.Height) = rect;
            if (Color(symbol) is { } color)
                lane.AccentColor = color;
            if (A(symbol, "AtomPD.LaneGeometry") == "1" || A(symbol, "AtomPD.Id")?.Contains("/lane/", StringComparison.Ordinal) == true)
            {
                diagram.BpmDiagramType = null;
                return true;
            }
        }

        var shape = new DiagramNodeSymbol
        {
            Id = Stable(symbol),
            ModelObjectId = laneId,
            Kind = group ? DiagramSymbolKind.BpmLaneGroup : DiagramSymbolKind.BpmParticipant,
            NativeSymbolType = symbol.Name.LocalName,
            ParentSymbolId = BpmParentSymbol(symbol),
            AccentColor = Color(symbol),
            X = rect.X,
            Y = rect.Y,
            Width = rect.Width,
            Height = rect.Height
        };
        diagram.NodeSymbols.Add(shape);
        local[XmlId(symbol)] = shape;
        return true;
    }

    private void ReadBpm()
    {
        if (_model.Element(C + "ProcessLanguage")?.Elements().FirstOrDefault() is { } language && A(language, "TargetID") is { } targetId && A(language, "TargetClassID") is { } targetClass)
        {
            var resource = Of("TargetModel").FirstOrDefault(e => A(e, "TargetModelID") == targetId);
            _doc.BpmProcessLanguage = new(Name(language), A(language, "Code") ?? Name(language), targetId, targetClass, resource == null ? null : A(resource, "TargetModelURL"));
        }

        foreach (var parent in Of("Package", "Process", "ChoreographyTask", "ConversationNode"))
            foreach (var collection in parent.Elements().Where(e => e.Name.Namespace == C && BpmOwnedCollections.Contains(e.Name.LocalName)))
                foreach (var member in collection.Elements().Where(e => e.Name.Namespace == O))
                    if (PdmXmlNamespaces.GetReferenceId(member) is { } id)
                        _bpmOwners[id] = Stable(parent);
        foreach (var e in Of("Package"))
            _doc.BpmPackages.Add(new(Stable(e), Name(e), A(e, "Code") ?? Name(e), _bpmOwners.GetValueOrDefault(XmlId(e))));
        foreach (var e in Of("OrganizationUnit"))
        {
            var lane = new BpmLane
            {
                Id = Stable(e),
                Name = Name(e),
                Code = A(e, "Code") ?? Name(e),
                Stereotype = A(e, "Stereotype"),
                OwnerId = _bpmOwners.GetValueOrDefault(XmlId(e))
            };
            _doc.BpmLanes.Add(lane);
            _lanes.Add(XmlId(e), lane.Id);
            _nodes.Add(XmlId(e), (lane.Id, DiagramSymbolKind.BpmParticipant));
        }

        var localProcessIds = Of("Process").Where(e=>A(e,"ObjectID")!=null)
            .ToLookup(e=>A(e,"ObjectID")!,Stable,StringComparer.OrdinalIgnoreCase);
        foreach (var e in Of(BpmObjectDefinition.All.Select(t => t.Type).Distinct().ToArray()))
        {
            string type = e.Name.LocalName;
            if (type == "Shortcut" && e.Parent?.Name != C + "Processes")
                continue;
            var definition = BpmObjectDefinition.All.First(x => x.Type == type);
            string? stereotype = A(e, "Stereotype");
            if (type == "Process")
            {
                if (e.Element(C + "BusinessProcessDiagrams") != null || e.Element(C + "Processes") != null
                    || string.Equals(stereotype,nameof(BpmNodeKind.SubProcess),StringComparison.OrdinalIgnoreCase))
                    definition = BpmObjectDefinition.All.Single(x => x.Kind == BpmNodeKind.SubProcess);
                else if (_legacyExport && Enum.TryParse<BpmNodeKind>(stereotype, true, out var legacyKind) && Enum.IsDefined(legacyKind))
                    definition = BpmObjectDefinition.All.Single(x => x.Kind == legacyKind);
            }

            var node = new BpmNode
            {
                Id = Stable(e),
                Name = Name(e),
                Code = A(e, "Code") ?? Name(e),
                Kind = definition.Kind,
                Stereotype = stereotype,
                EmbeddedFileContent = definition.Kind == BpmNodeKind.FileObject ? e.Element(PdmXmlNamespaces.AttributeNs + "FileObject.Content")?.Value : null,
                ExtendedAttributesText = e.Element(PdmXmlNamespaces.AttributeNs + "ExtendedAttributesText")?.Value,
                Description = A(e, "Comment") ?? A(e, "Description") ?? "",
                Performer = A(e, "Performer") ?? "",
                RelatedDataObjectId = A(e, "RelatedDataObjectId"),
                OwnerId = _bpmOwners.GetValueOrDefault(XmlId(e)),
                LaneId = BpmTarget(e, "OrganizationUnit"),
                ShortcutTargetId = A(e,"TargetID") is {} targetGuid ? localProcessIds[targetGuid].FirstOrDefault() ?? targetGuid : null,
                ShortcutTargetClassId = A(e, "TargetClassID"),
                ShortcutPackagePath = A(e, "TargetPackagePath"),
                InitiatingParticipantId = BpmTarget(e, "InitiatingParticipant"),
                RespondingParticipantId = BpmTarget(e, "RespondingParticipant"),
                InitiatingMessageId = BpmTarget(e, "InitiatingMessage"),
                ReturnMessageId = BpmTarget(e, "ReturnMessage")
            };
            if (Ref(e, "OrganizationUnit") != null && node.LaneId == null)
                Warn("BPM201", $"流程节点“{node.Name}”的组织单元无法解析。", e);
            _doc.BpmNodes.Add(node);
            _nodes.Add(XmlId(e), (node.Id, definition.SymbolKind));
        }

        foreach (var e in Of("Flow", "ResourceFlow", "ConversationLink", "ExtendedDependency"))
        {
            var(from, to) = Ends(e);
            string? stereotype = A(e, "Stereotype");
            BpmFlowKind kind = e.Name.LocalName switch
            {
                "ConversationLink" => BpmFlowKind.Conversation,
                "ExtendedDependency" => BpmFlowKind.ExtendedDependency,
                "ResourceFlow" => BpmFlowKind.Resource,
                _ when string.Equals(stereotype, "Message Flow", StringComparison.OrdinalIgnoreCase) => BpmFlowKind.Message,
                _ => BpmFlowKind.Sequence
            };
            int? access = null;
            if (kind == BpmFlowKind.Conversation)
                (from, to) = (Ref(e, "Participant"), Ref(e, "ConversationNode"));
            else if (kind == BpmFlowKind.Resource && Ref(e, "Process") is { } process && Ref(e, "Resource") is { } data)
            {
                access = (Flag(e, "ReadAccess") ? 1 : 0) | (Flag(e, "CreateAccess") ? 2 : 0) | (Flag(e, "UpdateAccess") ? 4 : 0) | (Flag(e, "DeleteAccess") ? 8 : 0);
                (from, to) = access == 1 ? (data, process) : (process, data);
            }

            if (!NodesExist(from, to, e))
                continue;
            var flow = new BpmFlow
            {
                Id = Stable(e),
                Kind = kind,
                Label = A(e, "Name") ?? "",
                Stereotype = stereotype,
                ResourceAccess = access,
                FlowType = A(e, "FlowType"),
                OwnerId = kind == BpmFlowKind.ExtendedDependency && e.Parent?.Parent is { } owner && owner != _model ? Stable(owner) : _bpmOwners.GetValueOrDefault(XmlId(e)),
                EventParentId = BpmTarget(e, "EventParent"),
                MessageFormatId = BpmTarget(e, "Format"),
                ConditionExpression = A(e, "ConditionExpression") ?? A(e, "Condition") ?? "",
                SourceNodeId = _nodes[from!].Id,
                TargetNodeId = _nodes[to!].Id
            };
            _doc.BpmFlows.Add(flow);
            string style = kind switch
            {
                BpmFlowKind.Message => "BpmMessageFlow",
                BpmFlowKind.Resource => "BpmResourceFlow",
                BpmFlowKind.Conversation => "BpmConversationLink",
                BpmFlowKind.ExtendedDependency => "BpmExtendedDependency",
                _ => "BpmFlow"
            };
            _relations.Add(XmlId(e), (flow.Id, from!, to!, style, flow.Label, "", ""));
        }
        ReadBpmExtensions();
    }

    /// <summary>保留 XEM 资源与命名集合的真实成员绑定；整个过程只解析本文件中的定义与引用。</summary>
    private void ReadBpmExtensions()
    {
        foreach (var entry in _model.Element(C + "ExtendedModelDefinitions")?.Elements(O + "Shortcut") ?? [])
        {
            if (PdmXmlNamespaces.GetReferenceId(entry) is not { } id || !_definitions.TryGetValue(id, out var shortcut)
                || A(shortcut, "TargetID") is not { } targetId || A(shortcut, "TargetClassID") is not { } targetClass) continue;
            var resource = Of("TargetModel").FirstOrDefault(e => string.Equals(A(e, "TargetModelID"), targetId, StringComparison.OrdinalIgnoreCase));
            _doc.BpmExtensionReferences.Add(new(Stable(shortcut), Name(shortcut), A(shortcut, "Code") ?? Name(shortcut),
                targetId, targetClass, resource == null ? null : Stable(resource), resource == null ? null : A(resource, "TargetModelURL"),
                A(shortcut, "GenerationType"), A(shortcut, "TargetStereotype")));
        }
        foreach (var collection in Of("ExtendedCollection"))
        {
            var members = new List<string>();
            foreach (var refNode in collection.Element(C + "Content")?.Elements() ?? [])
                if (PdmXmlNamespaces.GetReferenceId(refNode) is { } id && _definitions.TryGetValue(id, out var obj)
                    && (_nodes.ContainsKey(id) || _relations.ContainsKey(id) || obj.Name == O + "Package")) members.Add(Stable(obj));
            if (members.Count == 0 && collection.Element(C + "Content")?.Elements().Any() == true) continue;
            var owner = collection.Parent?.Parent;
            _doc.BpmExtendedCollections.Add(new(Stable(collection), Name(collection), A(collection, "ExtendedBaseCollection.CollectionName") ?? Name(collection),
                owner == null || owner == _model ? null : Stable(owner), members));
        }
    }
}
