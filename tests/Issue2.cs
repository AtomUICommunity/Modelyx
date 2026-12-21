#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
// .NET 10: dotnet run --file tests/Issue2.cs
using Modeling.Application.Sessions;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using System.Xml.Linq;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;
using Modeling.ModelXml.Export;
using Modeling.ModelXml.Parsing;
using Modeling.Persistence.Serialization;
using Modeling.Workbench.Canvas;
using Modeling.Workbench.Services;
using Modeling.Workbench.ViewModels;

static void Check(bool condition, string reason)
{
    if (!condition) throw new InvalidOperationException(reason);
}

static ModelDocument Fixture()
{
    Table MakeTable(string name, params string[] codes) => new()
    {
        Id = name, Code = name, DisplayName = name + "表", Comment = "测试说明",
        Columns = codes.Select(code => new Column
        {
            Id = name + code, Code = code, DisplayName = code, LogicalType = LogicalDataType.Integer,
            IsNullable = false, Comment = "字段说明"
        }).ToList()
    };
    var child = MakeTable("Orders", "Tenant", "Owner", "Amount");
    var parent = MakeTable("Users", "Tenant", "Id");
    var other = MakeTable("Staff", "Tenant", "Id", "Owner");
    foreach (var t in new[] { parent, other })
        t.Keys.Add(new() { Id = t.Id + "Key", Name = "PK_" + t.Code, IsPrimary = true,
            ColumnIds = [t.Id + "Tenant", t.Id + "Id"] });
    child.Indexes.Add(new() { Name = "IX_Amount", Columns = [new() { ColumnId = "OrdersAmount" }] });
    var doc = new ModelDocument
    {
        DisplayName = "回归模型", Tables = [child, parent, other],
        ForeignKeys = [new()
        {
            Id = "old", DisplayName = "原关系", ConstraintName = "FK_Orders_Users", ChildTableId = child.Id,
            ParentTableId = parent.Id, TargetKeyId = "UsersKey", ColumnPairs =
            [
                new() { ChildColumnId = "OrdersTenant", ParentColumnId = "UsersTenant" },
                new() { ChildColumnId = "OrdersOwner", ParentColumnId = "UsersId" }
            ]
        }]
    };
    foreach (var id in new[] { "a", "b" })
    {
        doc.Diagrams.Add(new Diagram
        {
            Id = id, Name = id, TableSymbols = doc.Tables.Select((t, i) =>
                new TableSymbol { Id = id + t.Id, TableId = t.Id, X = 350 * i }).ToList(),
            ForeignKeySymbols = [new() { Id = id + "line", ForeignKeyId = "old",
                SourceTableSymbolId = id + "Orders", TargetTableSymbolId = id + "Users" }],
            Annotations = [new() { Id = id + "only" }, new() { Id = id + "shared" },
                new() { Id = id + "file", Kind = DiagramAnnotationKind.FileObject }],
            NoteLinks = [
                new() { SourceId = id + "line", TargetId = id + "only" },
                new() { TargetId = id + "line", SourceId = id + "shared" },
                new() { SourceId = id + "shared", TargetId = id + "Users" },
                new() { SourceId = id + "line", TargetId = id + "file" }
            ]
        });
    }
    return doc;
}

var serializer = new JsonDocumentSerializer();
var input = Fixture();
var host = new MemoryHost(serializer.SerializeToJson(input));
var workspace = WorkbenchViewModel.CreateWorkspace(host, null);
string? preferences = """{"Completed":true}""";
workspace.InitializeAppearance(() => preferences, text => preferences = text);
await workspace.ActiveDocument!.OpenJsonModelCommand.ExecuteAsync(null);
var vm = workspace.ActiveDocument!;
Check(vm.ActiveDiagramId == "a", "未打开测试图纸");
string Order() => string.Join(",", vm.CanvasNodes.Single(n => n.TableId == "Orders").Columns.Select(c => c.ColumnId));
vm.MoveCanvasColumnCommand.Execute(new CanvasColumnMove("Orders", "OrdersAmount", "OrdersAmount"));
vm.MoveCanvasColumnCommand.Execute(new CanvasColumnMove("Orders", "OrdersAmount", "UsersId"));
Check(!vm.CanUndo, "同位置和跨表拖动不能产生撤销记录");
vm.MoveCanvasColumnCommand.Execute(new CanvasColumnMove("Orders", "OrdersAmount", "OrdersTenant"));
Check(Order() == "OrdersAmount,OrdersTenant,OrdersOwner", "画布跨行排序");
vm.UndoCommand.Execute(null);
Check(Order() == "OrdersTenant,OrdersOwner,OrdersAmount", "撤销画布排序");
vm.RedoCommand.Execute(null);
vm.HandleCanvasDoubleClickCommand.Execute("aOrders");
var editor = vm.TableProperties!;
Check(editor.Columns[0].Id == "OrdersAmount", "编辑器读取画布顺序");
editor.MoveColumn(editor.Columns[2], editor.Columns[0]);
Check(editor.ApplyCommand.CanExecute(null) && Order().StartsWith("OrdersAmount"), "草稿必须隔离");
editor.CancelCommand.Execute(null);
vm.HandleCanvasDoubleClickCommand.Execute("aOrders");
editor = vm.TableProperties!;
editor.MoveColumn(editor.Columns[2], editor.Columns[0]);
editor.AcceptCommand.Execute(null);
Check(Order() == "OrdersOwner,OrdersAmount,OrdersTenant", "应用草稿更新画布");
var saved = serializer.SerializeToJson(vm.CurrentDocument);
var reopened = serializer.DeserializeFromJson(saved).Document!;
Check(string.Join(",", reopened.Tables[0].Columns.Select(c => c.Id)) == Order(), "JSON 重开顺序");
var exporter = new PdmXmlExporter();
var importer = new PdmTwoPassImporter();
var original = exporter.ExportToPdmXml(input);
var updated = new NativeXmlChanges(original).Apply(original, exporter.ExportToPdmXml(reopened));
var imported = importer.ImportFromXml(updated, "order.pdm").Document!;
Check(imported.Tables.Single(t => t.Code == "Orders").Columns.Select(c => c.Code)
    .SequenceEqual(["Owner", "Amount", "Tenant"]), "原生文件写回顺序");
Check(new DocumentSession(imported).AnalyzeConnectionRemoval(imported.Diagrams[0].Id, imported.ForeignKeys.Single().Id)
    == new ConnectionImpact(2, 2, 2), "PDM 重开保留独占和共享批注关联");
vm.UndoCommand.Execute(null);
Check(Order().StartsWith("OrdersAmount"), "撤销编辑器排序");
vm.RedoCommand.Execute(null);
Check(Order().StartsWith("OrdersOwner"), "重做编辑器排序");

vm.SelectForeignKeyCommand.Execute("aline");
Check(vm.SelectedForeignKeyId == "old" && vm.CanvasEdges.Single().IsSelected, "命中具体连线并显示端点");
vm.ReconnectForeignKeyCommand.Execute(new CanvasReconnect("aline", false, "aStaff"));
var edit = vm.ConnectionEdit!;
Check(edit.HasSharedNotes && edit.Target?.Id == "StaffKey" && edit.Rows[1].Selected?.Id == "OrdersOwner", "父端复合键匹配");
edit.CancelCommand.Execute(null);
Check(serializer.SerializeToJson(vm.CurrentDocument) == saved, "取消不得更改原图");
vm.ReconnectForeignKeyCommand.Execute(new CanvasReconnect("aline", false, "aStaff"));
edit = vm.ConnectionEdit!;
edit.Rows[1].Selected = edit.Rows[0].Selected;
edit.ConfirmCommand.Execute(null);
Check(edit.Error.Length > 0 && vm.IsConnectionEditOpen && vm.CurrentDocument.FindForeignKey("old") != null, "重复映射提交失败");
edit.Rows[1].Selected = edit.Rows[1].Choices.Single(c => c.Id == "OrdersOwner");
edit.ConfirmCommand.Execute(null);
var replacement = vm.CurrentDocument.ForeignKeys.Single();
Check(replacement.Id != "old" && replacement.ParentTableId == "Staff" && replacement.ChildTableId == "Orders" &&
    replacement.ColumnPairs[1].ParentColumnId == "StaffId" && vm.CurrentDocument.Tables.Sum(t => t.Columns.Count) == 8,
    "改接必须替换外键并保留字段");
Check(vm.CurrentDocument.Diagrams[0].ForeignKeySymbols.Single().ForeignKeyId == replacement.Id &&
    vm.CurrentDocument.Diagrams[1].ForeignKeySymbols.Count == 0, "仅当前图纸有新关系");
Check(vm.CurrentDocument.Diagrams.All(d => d.NoteLinks.Count == 1 && d.Annotations.Count == 2 &&
    d.Annotations.Any(a => a.Id == d.Id + "shared")), "独占删除，共享保留，文件不删");
var nativeResult = new NativeXmlChanges(updated).Apply(exporter.ExportToPdmXml(reopened), exporter.ExportToPdmXml(vm.CurrentDocument));
var nativeModel = importer.ImportFromXml(nativeResult, "reconnect.pdm").Document!;
Check(nativeModel.Diagrams.Sum(d => d.ForeignKeySymbols.Count) == 1 &&
    nativeModel.Diagrams.All(d => d.NoteLinks.Count == 1 && d.Annotations.Count == 1), "原生文件改接保留共享便签和其余关联");
vm.UndoCommand.Execute(null);
Check(serializer.SerializeToJson(vm.CurrentDocument) == saved, "单步恢复两图、外键和批注");
vm.RedoCommand.Execute(null);
Check(vm.CurrentDocument.ForeignKeys.Single().Id == replacement.Id, "重做保留新外键标识");
vm.UndoCommand.Execute(null);

vm.HandleCanvasDeleteCommand.Execute("aline");
Check(vm.ConnectionEdit?.HasSharedNotes == true, "画布删除需确认共享批注");
vm.ConnectionEdit!.CancelCommand.Execute(null);
vm.HideConnectionCommand.Execute("aline");
vm.ConnectionEdit!.DeleteSharedNotes = true;
vm.ConnectionEdit.ConfirmCommand.Execute(null);
Check(vm.CurrentDocument.ForeignKeys.Count == 1 && vm.CurrentDocument.Diagrams[0].Annotations.Single().Kind == DiagramAnnotationKind.FileObject &&
    vm.CurrentDocument.Diagrams[0].NoteLinks.Count == 0 && vm.CurrentDocument.Diagrams[1].NoteLinks.Count == 4, "仅本图删除共享批注");
vm.UndoCommand.Execute(null);
vm.DeleteForeignKeyCommand.Execute("old");
vm.ConnectionEdit!.DeleteSharedNotes = true;
vm.ConnectionEdit.ConfirmCommand.Execute(null);
Check(vm.CurrentDocument.Diagrams.All(d => d.NoteLinks.Count == 0 && d.Annotations.Count == 1), "删除外键清理跨图共享批注");
vm.UndoCommand.Execute(null);

var session = new DocumentSession(Fixture());
var plan = new ForeignKeyReconnect(session.Document, "a", "aline", true, "aStaff");
Check(plan.SuggestedChildren.SequenceEqual(["StaffTenant", "StaffOwner"]), "子端按原子列代码匹配");
session.ReconnectForeignKey(plan, "UsersKey", false, plan.SuggestedChildren, true);
Check(session.Document.ForeignKeys.Single().ChildTableId == "Staff", "子端改接");
session.Undo();
var extra = session.Document.ForeignKeys.Single().Clone();
extra.Id = "extra";
extra.ConstraintName = "FK_extra";
session.AddForeignKey(extra);
Check(session.Document.Diagrams.All(d => d.ForeignKeySymbols.Count == 2), "普通新增仍跨图投影");
try
{
    session.ReconnectForeignKey(plan, "UsersKey", false, plan.SuggestedChildren, false);
    throw new Exception("过期计划不应提交");
}
catch (InvalidOperationException) { Check(session.Document.ForeignKeys.Count == 2, "过期改接不得影响其他操作"); }

var manual = Fixture();
var staff = manual.Tables[2];
staff.Keys.Clear();
staff.Indexes.Add(new() { Id = "unique", Name = "UQ_Staff", IsUnique = true, Columns = [new() { ColumnId = "StaffOwner" }] });
staff.Indexes.Add(new() { Name = "disabled", IsUnique = true, IsDisabled = true, Columns = [new() { ColumnId = "StaffId" }] });
var reverse = manual.Diagrams[0].ForeignKeySymbols[0];
(reverse.SourceTableSymbolId, reverse.TargetTableSymbolId) = (reverse.TargetTableSymbolId, reverse.SourceTableSymbolId);
session = new DocumentSession(manual);
plan = new ForeignKeyReconnect(session.Document, "a", "aline", true, "aStaff");
Check(plan.SuggestedTarget == null && plan.Targets.Single().Id == "unique", "反向符号、无法自动匹配时手动选择唯一索引");
session.ReconnectForeignKey(plan, "unique", true, ["OrdersOwner"], false);
var indexDoc = importer.ImportFromXml(exporter.ExportToPdmXml(session.Document), "index.pdm").Document!;
Check(indexDoc.ForeignKeys.Single().TargetIndexId == indexDoc.Tables.Single(t => t.Code == "Staff").Indexes[0].Id,
    "索引目标重开");
var ambiguous = Fixture();
var oldKey = ambiguous.Tables[1].Keys.Single();
oldKey.IsPrimary = false;
var firstKey = ambiguous.Tables[2].Keys.Single();
firstKey.IsPrimary = false;
var secondKey = firstKey.Clone();
secondKey.Id = "second";
secondKey.Name = "UQ_Staff2";
ambiguous.Tables[2].Keys.Add(secondKey);
session = new DocumentSession(ambiguous);
plan = new ForeignKeyReconnect(session.Document, "a", "aline", false, "aStaff");
Check(plan.SuggestedTarget == null && plan.Targets.Count == 2, "多个等价候选键必须显式选择");
var manualEdit = new ConnectionEditViewModel("改接", new ConnectionImpact(2, 2, 2), plan,
    draft => session.ReconnectForeignKey(plan, draft.Target!.Id, draft.Target.IsIndex,
        draft.Rows.Select(r => r.Selected!.Id!).ToArray(), false), () => { });
manualEdit.Target = manualEdit.Targets[1];
Check(manualEdit.Rows.All(row => row.Selected == null), "手动映射不得猜测列");
manualEdit.Rows[0].Selected = manualEdit.Rows[0].Choices.First(c => c.Id == "OrdersTenant");
manualEdit.Rows[1].Selected = manualEdit.Rows[1].Choices.First(c => c.Id == "OrdersOwner");
manualEdit.ConfirmCommand.Execute(null);
Check(session.Document.ForeignKeys.Single().TargetKeyId == "second", "确认手动候选键映射");

var incompatible = Fixture();
incompatible.Tables[2].Columns[1].LogicalType = LogicalDataType.BigInteger;
session = new DocumentSession(incompatible);
plan = new ForeignKeyReconnect(session.Document, "a", "aline", false, "aStaff");
Check(plan.SuggestedTarget == null, "不自动映射类型冲突");
try
{
    session.ReconnectForeignKey(plan, "StaffKey", false, ["OrdersTenant", "OrdersOwner"], true);
    throw new Exception("不兼容映射应拒绝");
}
catch (InvalidOperationException) { Check(!session.CanUndo && session.Document.FindForeignKey("old") != null, "失败不入栈"); }

var readOnly = Fixture();
readOnly.CurrentUserRole = "Reviewer";
session = new DocumentSession(readOnly);
plan = new ForeignKeyReconnect(session.Document, "a", "aline", false, "aStaff");
try
{
    session.ReconnectForeignKey(plan, "StaffKey", false, plan.SuggestedChildren, false);
    throw new Exception("只读会话不能改接");
}
catch (InvalidOperationException) { Check(!session.IsDirty && !session.CanUndo, "只读会话保持原样"); }

Check(!workspace.IsFirstRun && workspace.SqlPreviewFormat.BatchSeparator, "兼容缺少 SQL 设置的旧偏好");
var legacy = new ModelWorkspaceViewModel();
legacy.InitializeAppearance(() => """{"Completed":true,"SqlPreviewFormat":{"IncludeDbo":true,"AlignColumns":false}}""", _ => { });
Check(legacy.SqlPreviewFormat is { IncludeDbo: false, AlignColumns: false }, "升级时仅清除旧版自动写入的 dbo 前缀");
foreach (string option in new[] { "BatchSeparator", "LowerCase", "AlignColumns", "TableComments", "ColumnComments", "IncludeIndexes", "IncludeDbo" })
    workspace.ToggleSqlPreviewOptionCommand.Execute(option);
var restored = new ModelWorkspaceViewModel();
restored.InitializeAppearance(() => preferences, _ => { });
Check(!restored.IsFirstRun && restored.SqlPreviewFormat is { BatchSeparator: false, LowerCase: false,
    AlignColumns: false, TableComments: false, ColumnComments: false, IncludeIndexes: false, IncludeDbo: true }, "全局格式持久化");
foreach (var document in new[] { vm, await OpenAnotherModel() })
{
    document.HandleCanvasDoubleClickCommand.Execute("aOrders");
    var preview = document.TableProperties!;
    preview.Code = "OrderDraft";
    preview.SelectedTab = 6;
    var text = preview.SqlPreview;
    Check(text.Contains("CREATE TABLE") && text.Contains("OrderDraft") && !text.Contains("IX_Amount") &&
        !text.Contains("字段说明") && !text.Split('\n').Any(line => line.Trim() == "GO"), "不同模型共享预览格式");
    await preview.ExportSqlPreviewCommand.ExecuteAsync(null);
    Check(host.Name == "OrderDraft.sql" && host.Content == text && document.CurrentDocument.Tables[0].Code == "Orders",
        "按草稿表名导出完整预览，未提交草稿");
    host.Cancel = true;
    await preview.ExportSqlPreviewCommand.ExecuteAsync(null);
    Check(preview.ExportMessage.Contains("取消") && preview.SqlPreview == text, "取消保存不修改预览");
    host.Cancel = false;
    host.Fail = true;
    await preview.ExportSqlPreviewCommand.ExecuteAsync(null);
    Check(preview.ExportMessage.Contains("失败") && preview.SqlPreview == text, "写入失败保留预览");
    host.Fail = false;
    preview.Code = "Draft/Name?";
    preview.RefreshSqlPreviewCommand.Execute(null);
    await preview.ExportSqlPreviewCommand.ExecuteAsync(null);
    Check(host.Name == "Draft_Name_.sql" && host.Content == preview.SqlPreview, "文件名净化和失败后重试");
    preview.CancelCommand.Execute(null);
}

async Task<WorkbenchViewModel> OpenAnotherModel()
{
    await vm.OpenJsonModelCommand.ExecuteAsync(null);
    Check(workspace.ActiveDocument != vm, "新模型应共享工作区");
    return workspace.ActiveDocument!;
}

await CheckConceptualInteractions();
await CheckBrowserRelations();
CheckParallelInheritanceLinks();

// 两条分支拥有相同的父子端点，图符顺序与分支定义顺序相反，必须按分支本身的 ObjectID 回写。
static void CheckParallelInheritanceLinks()
{
    string first = Guid.NewGuid().ToString("D"), second = Guid.NewGuid().ToString("D");
    var model = new ModelDocument
    {
        Kind = ModelKind.Conceptual, DisplayName = "继承测试",
        ConceptualEntities = [new() { Id = "parent", DisplayName = "父类", Code = "P" },
            new() { Id = "child", DisplayName = "子类", Code = "C" }],
        ConceptualInheritances = [new() { Id = "hub", Name = "继承", ParentEntityId = "parent",
            ChildEntityIds = ["child", "child"], NativeChildLinkIds = new() { ["child"] = [first, second] } }],
        Diagrams = [new() { Name = "分支", Kind = DiagramKind.ConceptualEr,
            NodeSymbols = [
                new() { Id = "childSymbol", Kind = DiagramSymbolKind.ConceptualEntity, ModelObjectId = "child" },
                new() { Id = "hubSymbol", Kind = DiagramSymbolKind.InheritanceHub, ModelObjectId = "hub", X = 300 }],
            EdgeSymbols = new[] { second, first }.Select(id => new DiagramEdgeSymbol { ModelRelationId = "hub",
                StyleKind = "InheritanceLink", SourceNodeSymbolId = "childSymbol", TargetNodeSymbolId = "hubSymbol",
                NativeInheritanceLinkId = id }).ToList() }]
    };
    var writer = new MultiFormatXmlExporter();
    var reader = new MultiModelXmlImporter();
    var xml = XDocument.Parse(writer.ExportCdmXml(model));
    XElement[] Symbols(XDocument x) => x.Descendants().Where(e => e.Name.LocalName == "InheritanceLinkSymbol" && e.Attribute("Id") != null).ToArray();
    string[] References(XDocument x) => Symbols(x).Select(e => e.Descendants().Single(r => r.Name.LocalName == "InheritanceLink").Attribute("Ref")!.Value).ToArray();
    Symbols(xml)[0].SetAttributeValue("custom", "保留");
    var original = reader.ImportFromXml(xml.ToString(), "parallel.cdm").Document!;
    var json = new JsonDocumentSerializer();
    var changed = json.DeserializeFromJson(json.SerializeToJson(original.Clone())).Document!;
    Check(changed.Diagrams.Single().EdgeSymbols.Select(e => e.NativeInheritanceLinkId).SequenceEqual([second, first]), "继承分支标识经 JSON 保留");
    changed.DataItems.Add(new() { Code = "NEW", DisplayName = "新增" });
    changed.ConceptualEntities.First().Attributes.Add(new() { DataItemId = changed.DataItems.Single().Id });
    changed.Diagrams.Single().EdgeSymbols.First().BendPoints.Add(new(150, 120));
    string result = new NativeXmlChanges(xml.ToString()).Apply(writer.ExportCdmXml(original), writer.ExportCdmXml(changed));
    var saved = XDocument.Parse(result);
    Check(References(xml).Distinct().Count() == 2 && References(saved).SequenceEqual(References(xml)) &&
        Symbols(saved)[0].Attribute("custom")?.Value == "保留", "保存不合并、不复制分支，并保留原生扩展");
    var reopened = reader.ImportFromXml(result, "saved.cdm").Document!;
    Check(reopened.ConceptualEntities.Single(e => e.Code == "P").Attributes.Count == 1 &&
        reopened.Diagrams.Single().EdgeSymbols.Single(e => e.NativeInheritanceLinkId == second).BendPoints.Count == 1,
        "新增属性和指定分支的折点一起写回");
}

// 相同端点的两条关系，一条跨图显示，一条仅在模型中存在。搜索、删除及保存都应按标识区分。
static async Task CheckBrowserRelations()
{
    var doc = new ModelDocument
    {
        Kind = ModelKind.Conceptual, DisplayName = "浏览器",
        ConceptualEntities = [new() { Id = "A", Code = "A", DisplayName = "A" }, new() { Id = "B", Code = "B", DisplayName = "B" }],
        ConceptualRelationships = [
            new() { Id = "visible", EntityOneId = "A", EntityTwoId = "B", Code = "REL_TTID", DisplayName = "IDX_TTID" },
            new() { Id = "hidden", EntityOneId = "A", EntityTwoId = "B", Code = "REL_DTTID", DisplayName = "IDX_DTTID" }]
    };
    foreach (string id in new[] { "one", "two" })
        doc.Diagrams.Add(new Diagram
        {
            Id = id, Name = id, Kind = DiagramKind.ConceptualEr,
            NodeSymbols = doc.ConceptualEntities.Select(e => new DiagramNodeSymbol
                { Id = id + e.Id, ModelObjectId = e.Id, Kind = DiagramSymbolKind.ConceptualEntity }).ToList(),
            EdgeSymbols = [new() { Id = id + "edge", ModelRelationId = "visible", StyleKind = "CdmRelation",
                SourceNodeSymbolId = id + "B", TargetNodeSymbolId = id + "A" }]
        });
    var host = new MemoryHost(new MultiFormatXmlExporter().ExportCdmXml(doc), "relations.cdm");
    var workspace = WorkbenchViewModel.CreateWorkspace(host, null);
    await workspace.ActiveDocument!.OpenJsonModelCommand.ExecuteAsync(null);
    var model = workspace.ActiveDocument!;
    var root = model.WorkspaceExplorerRoots.Single();
    var folder = root.Children.Single().Children.Single(n => n.BadgeText == "REL");
    folder.IsExpanded = false;
    Check(folder.Children.Select(n => n.Title).SequenceEqual(["IDX_DTTID", "IDX_TTID"]), "模型关系按名称排序");
    model.SearchText = "IDX_";
    model.SearchText = "rel_dtt";
    for (int i = 0; i < 100 && model.BrowserSearchResults.Count == 0; i++) await Task.Delay(20);
    var target = model.BrowserSearchResults.Single(r => r.Node.Category == "ModelRelation").Node;
    Check(target == folder.Children[0] && target.IsUndrawnRelationship && target.CanDeleteRelation, "按代码检索未上图关系");
    model.SearchText = "";
    Check(model.WorkspaceExplorerRoots.Single() == root && !folder.IsExpanded && !model.IsBrowserSearchActive, "搜索不重建或展开原树");
    model.SelectedBrowserTreeNode = folder.Children[1];
    model.DeleteBrowserNodeCommand.Execute(target);
    Check(model.ConnectionEdit!.ImpactText.Contains("IDX_DTTID"), "右键操作指向命中行");
    model.ConnectionEdit.CancelCommand.Execute(null);
    Check(!model.CanUndo && model.CurrentDocument.ConceptualRelationships.Count == 2, "取消不更改模型");
    model.DeleteBrowserNodeCommand.Execute(target);
    model.ConnectionEdit!.ConfirmCommand.Execute(null);
    Check(model.CurrentDocument.ConceptualRelationships.Single().Code == "REL_TTID" &&
        model.CurrentDocument.Diagrams.All(d => d.EdgeSymbols.Count == 1), "仅删除未上图关系");
    await model.ExportCdmXmlCommand.ExecuteAsync(null);
    var saved = new MultiModelXmlImporter().ImportFromXml(host.Content!, "saved.cdm").Document!;
    Check(saved.ConceptualRelationships.Single().Code == "REL_TTID" &&
        saved.Diagrams.All(d => d.EdgeSymbols.Count == 1), "重新打开 CDM 保留另一条关系及所有图符");
    model.UndoCommand.Execute(null);
    Check(model.CurrentDocument.ConceptualRelationships.Count == 2, "撤销未上图关系删除");
    var drawn = model.WorkspaceExplorerRoots.Single().Children.Single().Children.Single(n => n.BadgeText == "REL").Children[1];
    model.DeleteBrowserNodeCommand.Execute(drawn);
    Check(model.ConnectionEdit!.ImpactText.Contains("2 张图纸"), "提示跨图影响");
    model.ConnectionEdit.ConfirmCommand.Execute(null);
    Check(model.CurrentDocument.ConceptualRelationships.Single().Code == "REL_DTTID" &&
        model.CurrentDocument.Diagrams.All(d => d.EdgeSymbols.Count == 0), "按关系标识清理所有图纸");

    var physical = WorkbenchViewModel.CreateWorkspace(new MemoryHost(new JsonDocumentSerializer().SerializeToJson(Fixture())), null);
    await physical.ActiveDocument!.OpenJsonModelCommand.ExecuteAsync(null);
    var pdm = physical.ActiveDocument!;
    var key = pdm.WorkspaceExplorerRoots.Single().Children.Single().Children.Single(n => n.BadgeText == "FK").Children.Single();
    pdm.DeleteBrowserNodeCommand.Execute(key);
    Check(pdm.ConnectionEdit!.HasSharedNotes, "外键显示共享批注提示");
    pdm.ConnectionEdit.ConfirmCommand.Execute(null);
    Check(pdm.CurrentDocument.ForeignKeys.Count == 0 && pdm.CurrentDocument.Diagrams.All(d => d.ForeignKeySymbols.Count == 0)
        && pdm.CurrentDocument.FindTable("Orders")!.Columns.Count == 3, "对象树删除外键保留表列");
    pdm.UndoCommand.Execute(null);
    Check(pdm.CurrentDocument.ForeignKeys.Count == 1, "撤销外键删除");
}

static async Task CheckConceptualInteractions()
{
    var doc = new ModelDocument
    {
        Kind = ModelKind.Conceptual, DisplayName = "概念模型",
        DataItems = new[] { "Key", "Name", "City" }.Select(code =>
            new DataItem { Id = code, Code = code, DisplayName = code, LogicalType = LogicalDataType.Integer }).ToList(),
        ConceptualEntities = [
            new() { Id = "A", Code = "A", DisplayName = "A", Attributes = [
                new() { Id = "key", DataItemId = "Key", IsPrimaryIdentifier = true, IsMandatory = true },
                new() { Id = "name", DataItemId = "Name" }, new() { Id = "city", DataItemId = "City" }] },
            new() { Id = "B", Code = "B", DisplayName = "B", Attributes = [new() { Id = "other", DataItemId = "City" }] },
            new() { Id = "C", Code = "C", DisplayName = "C" }
        ],
        ConceptualRelationships = [new() { Id = "rel", DisplayName = "旧关系", Code = "REL_2", Comment = "旧注释",
            EntityOneId = "A", EntityTwoId = "B", IsDependent = true, DependentRole = "A",
            OneToTwoRole = "角色一", TwoToOneRole = "角色二", OneToTwoCardinality = CardinalityKind.OneOrMany }]
    };
    foreach (string sheet in new[] { "first", "second" })
    {
        doc.Diagrams.Add(new Diagram
        {
            Id = sheet, Name = sheet, Kind = DiagramKind.ConceptualEr,
            NodeSymbols = doc.ConceptualEntities.Select((entity, i) => new DiagramNodeSymbol
            {
                Id = sheet + entity.Id, ModelObjectId = entity.Id, Kind = DiagramSymbolKind.ConceptualEntity,
                X = 360 * i, Y = 100, Width = 250, Height = 150
            }).ToList(),
            EdgeSymbols = [new() { Id = sheet + "edge", ModelRelationId = "rel", StyleKind = "CdmRelation",
                SourceNodeSymbolId = sheet + "B", TargetNodeSymbolId = sheet + "A" }],
            Annotations = [new() { Id = sheet + "only", Text = "独占" }, new() { Id = sheet + "shared", Text = "共享" }],
            NoteLinks = [
                new() { SourceId = sheet + "edge", TargetId = sheet + "only" },
                new() { SourceId = sheet + "shared", TargetId = sheet + "edge" },
                new() { SourceId = sheet + "shared", TargetId = sheet + "B", Label = "保留关联" }]
        });
    }

    var many = doc.Clone();
    many.ConceptualRelationships.Single().TwoToOneCardinality = CardinalityKind.ZeroOrMany;
    var conceptualSession = new DocumentSession(many);
    var stale = new ConceptualReconnect(conceptualSession.Document, "first", "firstedge", true, "firstC");
    conceptualSession.MoveConceptualAttribute("A", "name", "key");
    try
    {
        conceptualSession.ReconnectConceptualRelationship(stale, true);
        throw new Exception("过期的概念改接不应提交");
    }
    catch (InvalidOperationException)
    {
        Check(conceptualSession.Document.ConceptualRelationships.Single().Id == "rel" && conceptualSession.Undo() && !conceptualSession.CanUndo,
            "过期计划保留原关系且不入栈");
    }
    var manyPlan = new ConceptualReconnect(conceptualSession.Document, "second", "secondedge", false, "secondC");
    conceptualSession.ReconnectConceptualRelationship(manyPlan, false);
    Check(conceptualSession.Document.ConceptualRelationships.Single().IsManyToMany &&
        conceptualSession.Document.Diagrams[0].EdgeSymbols.Count == 0 &&
        conceptualSession.Document.Diagrams[1].EdgeSymbols.Single().StyleKind == "CdmManyToMany", "多对多关系仅在操作图纸重建");
    many.CurrentUserRole = "Reviewer";
    conceptualSession = new DocumentSession(many);
    try
    {
        conceptualSession.ReconnectConceptualRelationship(new ConceptualReconnect(conceptualSession.Document, "first", "firstedge", true, "firstC"), true);
        throw new Exception("只读会话不能改接概念关系");
    }
    catch (InvalidOperationException) { Check(!conceptualSession.IsDirty && !conceptualSession.CanUndo, "只读改接不写入"); }
    try
    {
        conceptualSession.MoveConceptualAttribute("A", "name", "key");
        throw new Exception("只读会话不能排序属性");
    }
    catch (InvalidOperationException) { Check(!conceptualSession.IsDirty && !conceptualSession.CanUndo, "只读排序不写入"); }

    // 从缺少属性和批注 ObjectID 的旧文件打开，覆盖原生增量保存路径。
    var xml = XDocument.Parse(new MultiFormatXmlExporter().ExportCdmXml(doc));
    xml.Descendants().Where(e => e.Name.LocalName == "ObjectID" &&
        e.Parent?.Name.LocalName is "EntityAttribute" or "NoteSymbol" or "NoteLinkSymbol").Remove();
    var noDiagram = new XDocument(xml);
    noDiagram.Descendants().Where(e => e.Name.LocalName is "DefaultDiagram" or "ConceptualDiagrams").Remove();
    var reader = new MultiModelXmlImporter();
    var writer = new MultiFormatXmlExporter();
    var legacy = reader.ImportFromXml(noDiagram.ToString(), "old.cdm").Document!;
    var generated = legacy.Diagrams.Single();
    var legacySession = new DocumentSession(legacy);
    legacySession.ReconnectConceptualRelationship(new ConceptualReconnect(legacySession.Document, generated.Id,
        generated.EdgeSymbols.Single().Id, true, generated.NodeSymbols.Last().Id), false);
    var updatedXml = new NativeXmlChanges(noDiagram.ToString()).Apply(writer.ExportCdmXml(legacy), writer.ExportCdmXml(legacySession.Document));
    var restoredLegacy = reader.ImportFromXml(updatedXml, "old.cdm").Document!;
    Check(restoredLegacy.FindConceptualEntity(restoredLegacy.ConceptualRelationships.Single().EntityOneId)!.Code == "C" &&
        restoredLegacy.Diagrams.Single().EdgeSymbols.Count == 1, "无图纸定义的旧 CDM 改接后写回默认图");
    var platform = new MemoryHost(xml.ToString(), "fixture.cdm");
    var work = WorkbenchViewModel.CreateWorkspace(platform, null);
    await work.ActiveDocument!.OpenJsonModelCommand.ExecuteAsync(null);
    var model = work.ActiveDocument!;
    CanvasShapeNode Node(string code) => model.CanvasShapeNodes.Single(n => n.Subtitle == code);
    string Codes() => string.Join(",", Node("A").EntityAttributeRows!.Select(r => r.Code));
    var a = Node("A");
    var rows = a.EntityAttributeRows!;
    Check(rows.Select(r => r.AttributeId).Distinct().Count() == 3 && rows[0].IsPrimaryIdentifier, "CDM 投影稳定属性标识");
    model.MoveCanvasColumnCommand.Execute(new CanvasColumnMove(a.ModelObjectId, rows[0].AttributeId, rows[0].AttributeId));
    model.MoveCanvasColumnCommand.Execute(new CanvasColumnMove(a.ModelObjectId, rows[0].AttributeId,
        Node("B").EntityAttributeRows!.Single().AttributeId));
    Check(!model.CanUndo, "CDM 原位、跨实体排序不修改历史");
    model.MoveCanvasColumnCommand.Execute(new CanvasColumnMove(a.ModelObjectId, rows[2].AttributeId, rows[0].AttributeId));
    Check(Codes() == "City,Key,Name" && Node("B").EntityAttributeRows!.Single().Code == "City", "画布排序保留共享数据项");
    model.UndoCommand.Execute(null);
    Check(Codes() == "Key,Name,City", "撤销概念属性排序");
    model.RedoCommand.Execute(null);
    model.HandleCanvasDoubleClickCommand.Execute(a.SymbolId);
    var draft = (ConceptualEntityPropertiesViewModel)model.ObjectProperties!;
    Check(draft.Attributes[0].Id == rows[2].AttributeId, "实体窗口读取画布顺序");
    draft.MoveAttributeTo(draft.Attributes[0], draft.Attributes[2]);
    Check(draft.ApplyCommand.CanExecute(null) && Codes() == "City,Key,Name", "拖动草稿未提前提交");
    draft.CancelCommand.Execute(null);
    model.HandleCanvasDoubleClickCommand.Execute(a.SymbolId);
    draft = (ConceptualEntityPropertiesViewModel)model.ObjectProperties!;
    draft.MoveAttributeTo(draft.Attributes[1], draft.Attributes[2]);
    draft.ApplyCommand.Execute(null);
    Check(!draft.HasError && Codes() == "City,Name,Key" && !draft.ApplyCommand.CanExecute(null), "应用属性行顺序");
    draft.AcceptCommand.Execute(null);
    model.UndoCommand.Execute(null);
    Check(Codes() == "City,Key,Name", "撤销属性窗口应用");
    model.RedoCommand.Execute(null);
    var json = new JsonDocumentSerializer();
    var before = json.SerializeToJson(model.CurrentDocument);
    var old = model.CanvasGenericEdges.Single();
    var c = Node("C").SymbolId;
    model.SelectForeignKeyCommand.Execute(old.SymbolId);
    Check(model.CanvasGenericEdges.Single().IsSelected && old.ErEndpoints?.Source == CardinalityKind.OneOrMany,
        "选中反向概念连线并按实际起点投影基数");
    model.ReconnectForeignKeyCommand.Execute(new CanvasReconnect(old.SymbolId, true, old.SourceSymbolId));
    model.ReconnectForeignKeyCommand.Execute(new CanvasReconnect(old.SymbolId, false, old.SourceSymbolId));
    model.ReconnectForeignKeyCommand.Execute(new CanvasReconnect(old.SymbolId, false, "missing"));
    Check(!model.IsConnectionEditOpen && before == json.SerializeToJson(model.CurrentDocument), "无效落点保留原关系");
    model.ReconnectForeignKeyCommand.Execute(new CanvasReconnect(old.SymbolId, true, c));
    Check(model.ConnectionEdit is { HasSharedNotes: true, RequiresMapping: false }, "概念改接确认不要求物理列");
    model.ConnectionEdit!.CancelCommand.Execute(null);
    Check(before == json.SerializeToJson(model.CurrentDocument), "取消改接保留原关系和批注");
    model.ReconnectForeignKeyCommand.Execute(new CanvasReconnect(old.SymbolId, true, c));
    model.ConnectionEdit!.DeleteSharedNotes = true;
    model.ConnectionEdit.ConfirmCommand.Execute(null);
    var changed = model.CurrentDocument.ConceptualRelationships.Single();
    Check(changed.EntityOneId == a.ModelObjectId && changed.EntityTwoId == Node("C").ModelObjectId &&
        model.CurrentDocument.Diagrams.All(d => d.Annotations.Count == 0 && d.NoteLinks.Count == 0), "改接起端并删除共享批注");
    model.UndoCommand.Execute(null);
    Check(before == json.SerializeToJson(model.CurrentDocument), "一次撤销恢复两图关系、批注及关联");

    model.HandleCanvasDeleteCommand.Execute(old.SymbolId);
    model.ConnectionEdit!.ConfirmCommand.Execute(null);
    Check(model.CurrentDocument.ConceptualRelationships.Count == 0 &&
        model.CurrentDocument.Diagrams.All(d => d.EdgeSymbols.Count == 0 && d.Annotations.Single().Text == "共享" &&
            d.NoteLinks.Single().Label == "保留关联"), "删除概念关系时清理两图独占批注，保留共享批注");
    model.UndoCommand.Execute(null);
    model.HideConnectionCommand.Execute(old.SymbolId);
    model.ConnectionEdit!.ConfirmCommand.Execute(null);
    Check(model.CurrentDocument.ConceptualRelationships.Count == 1 && model.CanvasGenericEdges.Count == 0 &&
        model.CanvasNoteLinks.Count == 1 && model.CurrentDocument.Diagrams[1].NoteLinks.Count == 3, "仅移除本图概念连线");
    model.UndoCommand.Execute(null);
    model.ReconnectForeignKeyCommand.Execute(new CanvasReconnect(old.SymbolId, false, c));
    model.ConnectionEdit!.ConfirmCommand.Execute(null);
    var fresh = model.CurrentDocument.ConceptualRelationships.Single();
    Check(fresh.Id != old.ModelRelationId && fresh.Code != "REL_2" && fresh.SourceObjectId == null && fresh.Comment == "" &&
        fresh.EntityOneId == Node("C").ModelObjectId && fresh.EntityTwoId == Node("B").ModelObjectId &&
        fresh.IsDependent && fresh.DependentRole == "A" && fresh.OneToTwoRole == "角色一" && fresh.TwoToOneRole == "角色二" &&
        model.CanvasGenericEdges.Single().IsSelected && model.CanvasGenericEdges.Single().SymbolId != old.SymbolId,
        "改接终端生成新关系，保留角色、方向和依赖");
    model.UndoCommand.Execute(null);
    model.RedoCommand.Execute(null);
    Check(model.CurrentDocument.ConceptualRelationships.Single().Id == fresh.Id, "重做恢复新关系标识");
    await model.ExportCdmXmlCommand.ExecuteAsync(null);
    var native = new MultiModelXmlImporter().ImportFromXml(platform.Content!, "saved.cdm").Document!;
    var copy = json.DeserializeFromJson(json.SerializeToJson(model.CurrentDocument)).Document!;
    foreach (var savedModel in new[] { native, copy })
    {
        var entity = savedModel.ConceptualEntities.Single(e => e.Code == "A");
        Check(entity.Attributes.Select(r => savedModel.FindDataItem(r.DataItemId)!.Code).SequenceEqual(["City", "Name", "Key"]) &&
            entity.Attributes.Last().IsPrimaryIdentifier && savedModel.DataItems.Count == 3, "CDM 和 JSON 重开保留顺序和主标识");
        var relation = savedModel.ConceptualRelationships.Single();
        Check(savedModel.FindConceptualEntity(relation.EntityOneId)!.Code == "C" &&
            savedModel.FindConceptualEntity(relation.EntityTwoId)!.Code == "B" &&
            savedModel.Diagrams[0].EdgeSymbols.Single().ModelRelationId == relation.Id && savedModel.Diagrams[1].EdgeSymbols.Count == 0 &&
            savedModel.Diagrams.All(d => d.Annotations.Single().Text == "共享" && d.NoteLinks.Single().Label == "保留关联" &&
                d.NoteLinks.Single().SourceId == d.Annotations.Single().Id &&
                d.NodeSymbols.Single(n => n.Id == d.NoteLinks.Single().TargetId).ModelObjectId == relation.EntityTwoId),
            "重开后新连线仅在当前图纸，跨图保留共享批注及其其他关联");
    }
}

sealed class MemoryHost(string json, string fileName = "fixture.json") : IWorkbenchPlatformService
{
    public bool Cancel, Fail;
    public string? Name, Content;
    public Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(string title, IReadOnlyList<string> patterns)
        => Task.FromResult<(string, string?, string)?>((fileName, null, json));
    public Task<(string FileName, string? LocalPath)?> SaveTextFileAsync(string title, string suggestedFileName, string defaultExtension, string content)
    {
        if (Fail) throw new IOException();
        if (Cancel) return Task.FromResult<(string, string?)?>(null);
        Name = suggestedFileName;
        Content = content;
        return Task.FromResult<(string, string?)?>((Name, null));
    }
    public Task<string?> SaveBinaryFileAsync(string title, string suggestedFileName, string defaultExtension, string mediaType, byte[] content)
        => throw new NotSupportedException();
    public Task<bool> CopyToClipboardAsync(string text) => Task.FromResult(false);
    public Task SetDarkModeAsync(bool isDarkMode) => Task.CompletedTask;
}
