using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Documents;

namespace Modeling.Workbench.ViewModels;

public sealed partial class ExtendedObjectPropertiesViewModel
{
    /// <summary>组织单元是泳道和编排/交谈参与者的业务对象，不与同名图符重复创建。</summary>
    private void LoadParticipant(ModelDocument doc, BpmLane lane)
    {
        Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("组织单元"), lane.Name);
        Add("Name", "名称", lane.Name);
        Add("Code", "代码", lane.Code);
        Add("Stereotype", "组织类型", lane.Stereotype, choices:
            [new(null, "（未指定）"), new("Pool", "池（Pool）"), new("Lane", "泳道（Lane）"), new("Participant", "参与者（Participant）")]);
        var owners = new List<ModelPropertyChoice> { new(null, "（模型根）") };
        owners.AddRange(doc.BpmPackages.Select(p => new ModelPropertyChoice(p.Id, "包 · " + p.Name)));
        owners.AddRange(doc.BpmNodes.Where(n => n.Kind is BpmNodeKind.Process or BpmNodeKind.SubProcess or BpmNodeKind.ChoreographyTask or BpmNodeKind.ConversationNode)
            .Select(n => new ModelPropertyChoice(n.Id, n.Name)));
        Add("OwnerId", "所属范围", lane.OwnerId, choices: owners);
    }

    private string? ValidateParticipant(ModelDocument doc, BpmLane source)
    {
        if ((FindField("Code").IsChanged || FindField("OwnerId").IsChanged) &&
            doc.BpmLanes.Any(l => l.Id != source.Id && l.OwnerId == Ref("OwnerId") &&
                string.Equals(l.Code, Text("Code"), StringComparison.OrdinalIgnoreCase))) return "该范围内已存在同代码的组织单元。";
        return null;
    }

    private void UpdateParticipant(BpmLane lane)
    {
        lane.Name = Edited("Name", lane.Name); lane.Code = Edited("Code", lane.Code);
        if (FindField("Stereotype").IsChanged) lane.Stereotype = Ref("Stereotype");
        if (FindField("OwnerId").IsChanged) lane.OwnerId = Ref("OwnerId");
    }

    private void LoadBpmFlow(ModelDocument doc, BpmFlow flow)
    {
        string? Endpoint(string id) => doc.FindBpmNode(id)?.Name ?? doc.BpmLanes.FirstOrDefault(l => l.Id == id)?.Name;
        string type = flow.Kind.ToString() switch
        {
            "Sequence" => "顺序流", "Resource" => "资源流", "Message" or "MessageFlow" => "消息流",
            "Conversation" or "ConversationLink" => "交谈连接", "ExtendedDependency" => "扩展依赖", var other => other
        };
        Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate(type), flow.Label);
        RelationEndpoints = $"{Endpoint(flow.SourceNodeId) ?? flow.SourceNodeId}　→　{Endpoint(flow.TargetNodeId) ?? flow.TargetNodeId}　（{type}）";
        Add("Label", "名称", flow.Label);
        Add("ConditionExpression", "条件表达式", flow.ConditionExpression, true);
        if (flow.EventParentId != null || doc.FindBpmNode(flow.SourceNodeId)?.Kind == BpmNodeKind.BoundaryEvent)
        {
            var hosts = new List<ModelPropertyChoice> { new(null, "（无）") };
            hosts.AddRange(doc.BpmNodes.Where(n => n.Kind is BpmNodeKind.Process or BpmNodeKind.SubProcess or BpmNodeKind.ChoreographyTask)
                .Select(n => new ModelPropertyChoice(n.Id, n.Name)));
            Add("EventParentId", "附着活动", flow.EventParentId, choices: hosts);
        }
    }

    /// <summary>只改当前事件流引用的图符的宿主；另一个活动复用相同事件定义时保持独立。</summary>
    private void UpdateBpmFlow(ModelDocument doc, BpmFlow flow)
    {
        flow.Label = Edited("Label", flow.Label);
        flow.ConditionExpression = Edited("ConditionExpression", flow.ConditionExpression, false);
        if (!Fields.Any(f => f.Key == "EventParentId" && f.IsChanged)) return;
        flow.EventParentId = Ref("EventParentId");
        foreach (var d in doc.Diagrams)
        {
            foreach (var edge in d.EdgeSymbols.Where(e => e.ModelRelationId == flow.Id))
            {
                var shape = d.NodeSymbols.FirstOrDefault(s => s.ModelObjectId == flow.SourceNodeId && (s.Id == edge.SourceNodeSymbolId || s.Id == edge.TargetNodeSymbolId));
                if (shape == null) continue;
                bool stillUsed = d.EdgeSymbols.Any(other => other.ModelRelationId != flow.Id &&
                    (other.SourceNodeSymbolId == shape.Id || other.TargetNodeSymbolId == shape.Id) &&
                    doc.BpmFlows.Any(f => f.Id == other.ModelRelationId && f.SourceNodeId == flow.SourceNodeId && f.EventParentId != flow.EventParentId));
                if (stillUsed)
                {
                    // 一个事件图符还有指向原宿主的出线时，保留它并给当前流使用目标活动上的独立图符。
                    var existing = d.NodeSymbols.FirstOrDefault(s => s.Id != shape.Id && s.ModelObjectId == shape.ModelObjectId &&
                        (flow.EventParentId == null ? s.ParentSymbolId == null :
                            d.NodeSymbols.Any(host => host.Id == s.ParentSymbolId && host.ModelObjectId == flow.EventParentId)));
                    var replacement = existing ?? shape.Clone();
                    if (existing == null) { replacement.Id = Guid.NewGuid().ToString("N"); d.NodeSymbols.Add(replacement); }
                    if (edge.SourceNodeSymbolId == shape.Id) edge.SourceNodeSymbolId = replacement.Id;
                    if (edge.TargetNodeSymbolId == shape.Id) edge.TargetNodeSymbolId = replacement.Id;
                    shape = replacement;
                }
                BpmBoundaryAttachment.Move(d, shape, flow.EventParentId);
            }
        }
    }
}
