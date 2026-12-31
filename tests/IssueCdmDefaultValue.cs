#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
#:property PublishAot=false
// dotnet run --file tests/IssueCdmDefaultValue.cs
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Modeling.Application.Sessions;
using Modeling.Application.Transform;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;
using Modeling.ModelXml.Export;
using Modeling.ModelXml.Parsing;
using Modeling.Persistence.Serialization;
using Modeling.Workbench.ViewModels;

/// <summary>遇到默认值丢失时标明发生问题的编辑或转换环节。</summary>
/// <param name="condition">当前环节应满足的约束。</param>
/// <param name="message">失败时报告的业务场景。</param>
/// <exception cref="InvalidOperationException">回读结果不符合预期。</exception>
static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var item = new DataItem
{
    DisplayName = "标志", Code = "SAMPLE_FLAG", LogicalType = LogicalDataType.Decimal,
    RawDataType = "N1,0", Precision = 1, Scale = 0
};
var entity = new ConceptualEntity
{
    DisplayName = "示例", Code = "SAMPLE",
    Attributes = [new ConceptualAttribute { DataItemId = item.Id, IsMandatory = true }]
};
var doc = new ModelDocument { Kind = ModelKind.Conceptual, DisplayName = "Sample", DataItems = [item], ConceptualEntities = [entity] };
var xml = new MultiFormatXmlExporter();
var importer = new MultiModelXmlImporter();
var before = xml.ExportCdmXml(doc);
Check(!before.Contains("a:DefaultValue"), "未设置默认值时不应写出空节点");
var session = new DocumentSession(doc, false);
var editor = new ConceptualEntityPropertiesViewModel(session, session.Document.ConceptualEntities.Single(), entity.Attributes[0].Id, () => { });
editor.Attributes.Single().DefaultValue = "0";
Check(editor.ApplyCommand.CanExecute(null), "只修改默认值也应允许应用");
editor.ApplyCommand.Execute(null);
Check(session.Document.DataItems.Single().DefaultValue == "0", "应用默认值失败：" + editor.ErrorText);
Check(session.Undo() && session.Document.DataItems.Single().DefaultValue is null, "撤销应回到未设置状态");
Check(session.Redo() && session.Document.DataItems.Single().DefaultValue == "0", "重做应恢复零值");

// 按原生工作台保存方式合并，额外属性用于检查不相关元数据是否保留。
var original = before.Replace("</a:Code>", "</a:Code><a:Extra>保留</a:Extra>");
var updated = xml.ExportCdmXml(session.Document);
var saved = new NativeXmlChanges(original).Apply(before, updated);
Check(saved.Contains("保留") && XDocument.Parse(saved).Descendants(XName.Get("DefaultValue", "attribute")).Single().Value == "0",
    "原生保存未写入默认值或丢失扩展属性");
var reloaded = importer.ImportFromXml(saved, "sample.cdm").Document!;
Check(reloaded.DataItems.Single().DefaultValue == "0", "重新打开 CDM 后默认值丢失");
var json = new JsonDocumentSerializer();
var node = JsonNode.Parse(json.SerializeToJson(reloaded))!;
var dataItem = node["dataItems"]![0]!.AsObject();
Check((string?)dataItem["defaultValue"] == "0", "工作台 JSON 未返回默认值");
dataItem["defaultValue"] = "'A&B'";
var edited = json.DeserializeFromJson(node.ToJsonString()).Document!;
Check(importer.ImportFromXml(xml.ExportCdmXml(edited), "edited.cdm").Document!.DataItems.Single().DefaultValue == "'A&B'",
    "带引号和特殊字符的默认值未正确往返");
dataItem.Remove("defaultValue");
Check(json.DeserializeFromJson(node.ToJsonString()).Document!.DataItems.Single().DefaultValue is null, "旧版 JSON 不能凭空生成默认值");

var logical = new ConceptualToLogicalTransformer().Transform(reloaded);
var ldm = importer.ImportFromXml(xml.ExportLdmXml(logical), "sample.ldm").Document!;
Check(ldm.LogicalEntities.Single().Attributes.Single().DefaultValue == "0", "逻辑属性默认值丢失");
var physical = new LogicalToPhysicalTransformer().Transform(ldm);
Check(physical.Tables.Single().Columns.Single().DefaultValue == "0", "生成物理列时丢失零值");
var physicalXml = new PdmXmlExporter().ExportToPdmXml(physical);
Check(physicalXml.Contains("<a:DefaultValue>0</a:DefaultValue>"), "PDM 未写出默认值");
var pdm = importer.ImportFromXml(physicalXml, "sample.pdm").Document!;
Check(pdm.Tables.Single().Columns.Single() is { DefaultValue: "0", IsNullable: false }, "PDM 往返后默认值或必填丢失");

// 已有物理模型未受上游管理的默认值应保留，显式设置后应能同步更新。
var target = physical.Clone();
target.Tables.Single().Columns.Single().DefaultValue = "1";
var merged = NativePdmUpdate.Build(target, physical, new(null, null), c => c.LogicalType.ToString());
Check(merged.Tables.Single().Columns.Single().DefaultValue == "0", "原生物理模型增量更新漏掉默认值");
var unconfigured = physical.Clone();
unconfigured.Tables.Single().Columns.Single().DefaultValue = null;
var retained = NativePdmUpdate.Build(target, unconfigured, new(null, null), c => c.LogicalType.ToString());
Check(retained.Tables.Single().Columns.Single().DefaultValue == "1", "未声明默认值时不能覆盖物理端独立配置");
var reverse = new ModelDocument { Tables = pdm.Tables };
new PhysicalToLogicalReverseSyncService().ReverseSyncPhysicalToLogicalAndConceptual(reverse);
Check(reverse.DataItems.Single().DefaultValue == "0" && reverse.LogicalEntities.Single().Attributes.Single().DefaultValue == "0",
    "从物理列新建数据项和逻辑属性时应保留零值");

var owner = ldm.LogicalEntities.Single();
var draft = new LogicalAttributeDraftViewModel(owner.Attributes.Single()) { DefaultValue = "1" };
Check(draft.HasChanges && draft.ToAttribute().DefaultValue == "1", "逻辑属性只改默认值也应生效");
var peer = new Modeling.Domain.Logical.LogicalEntity { Attributes = [draft.ToAttribute()] };
var shared = peer.Attributes.Single();
shared.Id = Guid.NewGuid().ToString("N");
LogicalDefinitionReuse.Synchronize(peer, new(), [owner, peer], true, new Dictionary<string, string>(), false);
Check(shared.SharedDefinitionId is null && shared.DefaultValue == "1", "默认值不同的属性不能自动合并");
LogicalDefinitionReuse.Synchronize(peer, peer.Clone(), [owner, peer], true,
    new Dictionary<string, string> { [shared.Id] = owner.Attributes.Single().Id }, false);
Check(owner.Attributes.Single().DefaultValue == "1", "明确共享的逻辑属性应同步默认值");

var clear = new ConceptualEntityPropertiesViewModel(session, session.Document.ConceptualEntities.Single(), null, () => { });
clear.Attributes.Single().DefaultValue = "";
clear.ApplyCommand.Execute(null);
var cleared = new NativeXmlChanges(saved).Apply(updated, xml.ExportCdmXml(session.Document));
Check(!cleared.Contains("a:DefaultValue") && cleared.Contains("保留"), "清空后仍残留默认值或丢失扩展属性");
Console.WriteLine("CDM defaults: editor, undo/redo, native XML, JSON, LDM and PDM passed.");
