using System.Xml.Linq;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Diagrams;
using Modeling.ModelXml.Parsing;

namespace Modeling.ModelXml.Export;

internal sealed partial class BehaviorModelXmlWriter
{
    /// <summary>先建立标识，再按真实拥有者写入集合，最后绑定独立的消息、执行流、资源流和会话关系。</summary>
    private void WriteBusinessProcess()
    {
        if (_document.BpmProcessLanguage is { } language)
        {
            var shortcut = Definition("Shortcut", _document.Id + "/ProcessLanguage", language.Name, language.Code);
            shortcut.Add(Attr("TargetID", language.TargetId), Attr("TargetClassID", language.TargetClassId));
            Append(_model, "ProcessLanguage", shortcut);
            if (language.ResourceUrl != null)
            {
                var resource = Definition("TargetModel", _document.Id + "/XPL", language.Name, language.Code);
                resource.Add(Attr("TargetModelURL", language.ResourceUrl), Attr("TargetModelID", language.TargetId), Attr("TargetModelClassID", language.TargetClassId), Ref("SessionShortcuts", shortcut));
                Append(_model, "TargetModels", resource);
            }
        }

        foreach (var p in _document.BpmPackages)
            _packages[p.Id] = Definition("Package", p.Id, p.Name, p.Code);
        foreach (var p in _document.BpmPackages)
            Append(BpmOwner(p.ParentId, _packages[p.Id]), "Packages", _packages[p.Id]);
        foreach (var lane in _document.BpmLanes)
        {
            var e = Definition("OrganizationUnit", lane.Id, lane.Name, lane.Code);
            e.Add(Attr("Stereotype", lane.Stereotype));
            _lanes.Add(lane.Id, e);
            _nodes.Add(lane.Id, e);
        }

        foreach (var node in _document.BpmNodes)
        {
            var definition = BpmObjectDefinition.All.Single(x => x.Kind == node.Kind);
            var e = Definition(definition.Type, node.Id, node.Name, node.Code);
            e.Add(Attr("Comment", node.Description), Attr("Performer", node.Performer), Attr("RelatedDataObjectId", node.RelatedDataObjectId), Attr("Stereotype", node.Stereotype ?? (node.Kind == BpmNodeKind.SubProcess ? "SubProcess" : null)));
            e.Add(Attr("ExtendedAttributesText", node.ExtendedAttributesText));
            if (node.Kind == BpmNodeKind.FileObject) e.Add(Attr("FileObject.Content", node.EmbeddedFileContent));
            _nodes.Add(node.Id, e);
        }

        foreach (var lane in _document.BpmLanes)
            Append(BpmOwner(lane.OwnerId, _lanes[lane.Id]), "OrganizationUnits", _lanes[lane.Id]);
        XElement? localShortcutModel=null;
        foreach (var node in _document.BpmNodes)
        {
            var e = _nodes[node.Id];
            if (node.Kind==BpmNodeKind.ProcessShortcut)
            {
                string? target=node.ShortcutTargetId;
                if (target!=null && _nodes.TryGetValue(target,out var referenced) && referenced.Name==O+"Process")
                {
                    target=referenced.Element(A+"ObjectID")!.Value;
                    if (localShortcutModel==null)
                    {
                        localShortcutModel=Definition("TargetModel",_document.Id+"/LocalProcesses",_document.DisplayName,_document.DisplayName);
                        localShortcutModel.Add(Attr("TargetModelURL","file:///."),Attr("TargetModelID",PdmXmlExporter.FormatObjectId(_document.Id)),
                            Attr("TargetModelClassID","3D3C409C-B60D-430E-A1C4-B880653AC634"));
                        Append(_model,"TargetModels",localShortcutModel);
                    }
                    Append(localShortcutModel,"SessionShortcuts",new XElement(O+"Shortcut",new XAttribute("Ref",e.Attribute("Id")!.Value)));
                }
                e.Add(Attr("TargetID",target),Attr("TargetClassID",node.ShortcutTargetClassId),Attr("TargetPackagePath",node.ShortcutPackagePath),
                    Attr("TargetStereotype","Process"));
            }
            AddBpmRef(e, "OrganizationUnit", node.LaneId, _lanes);
            AddBpmRef(e, "InitiatingParticipant", node.InitiatingParticipantId, _lanes);
            AddBpmRef(e, "RespondingParticipant", node.RespondingParticipantId, _lanes);
            Append(BpmOwner(node.OwnerId, e), BpmObjectDefinition.All.Single(d => d.Kind == node.Kind).Collection, e);
        }

        foreach (var flow in _document.BpmFlows)
        {
            if (!_nodes.TryGetValue(flow.SourceNodeId, out var source) || !_nodes.TryGetValue(flow.TargetNodeId, out var target))
                continue;
            string type = flow.Kind switch
            {
                BpmFlowKind.Resource => "ResourceFlow",
                BpmFlowKind.Conversation => "ConversationLink",
                BpmFlowKind.ExtendedDependency => "ExtendedDependency",
                _ => "Flow"
            };
            var e = Definition(type, flow.Id, flow.Label, flow.Label);
            e.Add(Attr("Stereotype", flow.Stereotype ?? (flow.Kind == BpmFlowKind.Message ? "Message Flow" : null)), Attr("FlowType", flow.FlowType), Attr("ConditionExpression", flow.ConditionExpression));
            if (flow.Kind == BpmFlowKind.Conversation)
                e.Add(Ref("Participant", source), Ref("ConversationNode", target));
            else if (flow.Kind == BpmFlowKind.Resource && (IsBpmResource(source) || IsBpmResource(target)))
            {
                bool read = IsBpmResource(source);
                int access = flow.ResourceAccess ?? (read ? 1 : 4);
                foreach (var(bit, attribute)in new[]
                {
                    (1, "ReadAccess"),
                    (2, "CreateAccess"),
                    (4, "UpdateAccess"),
                    (8, "DeleteAccess")
                }

                )
                    if ((access & bit) != 0)
                        e.Add(Attr(attribute, "1"));
                e.Add(Ref("Resource", read ? source : target), Ref("Process", read ? target : source));
            }
            else
                e.Add(Ref("Object1", target), Ref("Object2", source));
            AddBpmRef(e, "EventParent", flow.EventParentId, _nodes);
            AddBpmRef(e, "Format", flow.MessageFormatId, _nodes);
            _relations.Add(flow.Id, e);
            Append(BpmOwner(flow.OwnerId, e), flow.Kind == BpmFlowKind.ExtendedDependency ? "ChildTraceabilityLinks" : type + "s", e);
        }

        foreach (var node in _document.BpmNodes.Where(n => n.Kind == BpmNodeKind.ChoreographyTask))
        {
            AddBpmRef(_nodes[node.Id], "InitiatingMessage", node.InitiatingMessageId, _relations);
            AddBpmRef(_nodes[node.Id], "ReturnMessage", node.ReturnMessageId, _relations);
        }
        WriteBpmExtensions();
    }

    /// <summary>以新文件中的 XML 局部标识重建扩展集合、扩展资源及其会话快捷方式。</summary>
    private void WriteBpmExtensions()
    {
        foreach (var extension in _document.BpmExtensionReferences)
        {
            var shortcut = Definition("Shortcut", extension.Id, extension.Name, extension.Code);
            shortcut.Add(Attr("TargetID", extension.TargetId), Attr("TargetClassID", extension.TargetClassId),
                Attr("GenerationType", extension.GenerationType), Attr("TargetStereotype", extension.TargetStereotype));
            Append(_model, "ExtendedModelDefinitions", shortcut);
            if (extension.ResourceId == null) continue;
            var resource = Definition("TargetModel", extension.ResourceId, extension.Name, extension.Code);
            resource.Add(Attr("TargetModelURL", extension.ResourceUrl), Attr("TargetModelID", extension.TargetId),
                Attr("TargetModelClassID", extension.TargetClassId), Ref("SessionShortcuts", shortcut));
            Append(_model, "TargetModels", resource);
        }
        foreach (var entry in _document.BpmExtendedCollections)
        {
            var collection = Definition("ExtendedCollection", entry.Id, entry.Name);
            collection.Add(Attr("ExtendedBaseCollection.CollectionName", entry.CollectionName));
            foreach (string id in entry.MemberIds)
                if (_nodes.TryGetValue(id, out var node) || _relations.TryGetValue(id, out node) || _packages.TryGetValue(id, out node))
                    Append(collection, "Content", new XElement(node.Name, new XAttribute("Ref", node.Attribute("Id")!.Value)));
            Append(BpmOwner(entry.OwnerId, collection), "ExtendedCollections", collection);
        }
    }

    /// <summary>变量和传统资源均可用作数据关联端点。</summary>
    private static bool IsBpmResource(XElement e) => e.Name == O + "Variable" || e.Name == O + "Resource";
    /// <summary>找出模型、包或复合流程中的集合容器；损坏的循环归属回退到根模型。</summary>
    private XElement BpmOwner(string? id, XElement child)
    {
        var owner = id != null && _nodes.TryGetValue(id, out var node) ? node : PackageOwner(id);
        return owner.AncestorsAndSelf().Contains(child) ? _model : owner;
    }

    /// <summary>仅当目标存在时写出引用，避免输出无法解析的本文件 Id。</summary>
    private static void AddBpmRef(XElement owner, string collection, string? id, Dictionary<string, XElement> lookup)
    {
        if (id != null && lookup.TryGetValue(id, out var target))
            owner.Add(Ref(collection, target));
    }

    /// <summary>同一消息格式在消息流和编排图上使用不同图符，泳道、池与会话参与方也分别编码。</summary>
    private static string BpmSymbolName(DiagramNodeSymbol node, XElement target)
    {
        if (target.Name == O + "OrganizationUnit")
            return node.NativeSymbolType is "SwimpoolSymbol" or "OrganizationUnitConversationDiagramSymbol" ? node.NativeSymbolType : "SwimlaneSymbol";
        if (target.Name == O + "MessageFormat" && node.NativeSymbolType == "FormatChoreographyDiagramSymbol")
            return node.NativeSymbolType;
        return BpmObjectDefinition.All.FirstOrDefault(d => d.Type == target.Name.LocalName)?.SymbolType ?? SymbolTag(target);
    }

    /// <summary>所有图符建立后再安放父子成员，兼容文件中先出现边、再出现宿主符号的顺序。</summary>
    private static void NestBpmSymbols(Diagram diagram, Dictionary<string, XElement> symbols)
    {
        var memberships = diagram.NodeSymbols.Select(n => (n.Id, n.ParentSymbolId)).Concat(diagram.EdgeSymbols.Select(e => (e.Id, e.ParentSymbolId)));
        foreach (var(id, parentId)in memberships)
        {
            if (parentId == null || !symbols.TryGetValue(id, out var child) || !symbols.TryGetValue(parentId, out var parent) || parent.AncestorsAndSelf().Contains(child))
                continue;
            child.Remove();
            Append(parent, child.Name == O + "FormatSymbol" && parent.Name == O + "FlowSymbol" ? "MessageSymbol" : "SubSymbols", child);
        }
    }
}
