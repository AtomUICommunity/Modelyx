#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
// .NET 10: dotnet run --file tests/Issue2.cs
using Modeling.Application.Sessions;
using Modeling.Domain.Diagrams;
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
foreach (string option in new[] { "BatchSeparator", "LowerCase", "AlignColumns", "TableComments", "ColumnComments", "IncludeIndexes" })
    workspace.ToggleSqlPreviewOptionCommand.Execute(option);
var restored = new ModelWorkspaceViewModel();
restored.InitializeAppearance(() => preferences, _ => { });
Check(!restored.IsFirstRun && restored.SqlPreviewFormat is { BatchSeparator: false, LowerCase: false,
    AlignColumns: false, TableComments: false, ColumnComments: false, IncludeIndexes: false }, "全局格式持久化");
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

sealed class MemoryHost(string json) : IWorkbenchPlatformService
{
    public bool Cancel, Fail;
    public string? Name, Content;
    public Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(string title, IReadOnlyList<string> patterns)
        => Task.FromResult<(string, string?, string)?>(("fixture.json", null, json));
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
