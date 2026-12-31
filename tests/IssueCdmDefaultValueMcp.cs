#:project ../src/Modelyx.Mcp/Modelyx.Mcp.csproj
#:package Avalonia.Headless@12.2.2
#:property PublishAot=false
#:property NuGetAudit=false
// dotnet run --file tests/IssueCdmDefaultValueMcp.cs
using System.Reflection;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Application.Validation;
using Modeling.Workbench.Bootstrap;
using Modeling.Workbench.ViewModels;
using Modeling.Workbench.Views;
using Modelyx.Mcp;

/// <summary>断言业务结果，失败时让文件式测试返回非零退出码。</summary>
static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

/// <summary>驱动无界面平台的 UI 队列，等待实际文件读写与命令完成。</summary>
static void Wait(Task task)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    while (!task.IsCompleted)
    {
        Dispatcher.UIThread.RunJobs();
        timeout.Token.ThrowIfCancellationRequested();
        Thread.Sleep(5);
    }
    task.GetAwaiter().GetResult();
    Dispatcher.UIThread.RunJobs();
}

AppBuilder.Configure(() => new Modeling.Workbench.App())
    .UseHeadless(new AvaloniaHeadlessPlatformOptions()).ConfigureAtomUIWorkbench().SetupWithoutStarting();

const string code = "ENABLED_FLAG";
const string sample = """
    <Model xmlns:a="attribute" xmlns:c="collection" xmlns:o="object">
      <o:RootObject Id="o1"><c:Children><o:Model Id="o2">
        <a:Name>测试模型</a:Name>
        <c:DataItems>
          <o:DataItem Id="d1"><a:Name>编号</a:Name><a:Code>ID</a:Code><a:DataType>I</a:DataType><a:DefaultValue>7</a:DefaultValue></o:DataItem>
          <o:DataItem Id="d2"><a:ObjectID>item-flag</a:ObjectID><a:Name>启用标志</a:Name><a:Code>ENABLED_FLAG</a:Code>
            <a:DataType>N1,0</a:DataType><a:Length>1</a:Length><a:Precision>0</a:Precision><a:Comment>业务备注</a:Comment><a:Extension>keep</a:Extension></o:DataItem>
        </c:DataItems>
        <c:Entities><o:Entity Id="e1"><a:Name>示例商品</a:Name><a:Code>SAMPLE_PRODUCT</a:Code>
          <c:Attributes>
            <o:EntityAttribute Id="a1"><a:BaseAttribute.Mandatory>1</a:BaseAttribute.Mandatory><c:DataItem><o:DataItem Ref="d1"/></c:DataItem></o:EntityAttribute>
            <o:EntityAttribute Id="a2"><a:BaseAttribute.Mandatory>1</a:BaseAttribute.Mandatory><c:DataItem><o:DataItem Ref="d2"/></c:DataItem></o:EntityAttribute>
          </c:Attributes>
          <c:Identifiers><o:Identifier Id="pk"><a:Name>PK</a:Name><c:Identifier.Attributes><o:EntityAttribute Ref="a1"/></c:Identifier.Attributes></o:Identifier></c:Identifiers>
          <c:PrimaryIdentifier><o:Identifier Ref="pk"/></c:PrimaryIdentifier>
        </o:Entity></c:Entities>
      </o:Model></c:Children></o:RootObject>
    </Model>
    """;
var dir = Directory.CreateTempSubdirectory("Modelyx-CDM-");
var path = Path.Combine(dir.FullName, "sample.cdm");
var assembly = typeof(DesktopMcpServer).Assembly;

/// <summary>仅在测试进程内构造 MCP 工具，不启动监听或连接桌面应用。</summary>
object Create(string type, params object?[] args) =>
    Activator.CreateInstance(assembly.GetType("Modelyx.Mcp." + type, true)!, args)!;

/// <summary>调用实际注册的工具方法并解析其 JSON 返回值。</summary>
static JsonNode Call(object tool, string method, params object?[] args)
{
    var task = (Task<string>)tool.GetType().GetMethod(method)!.Invoke(tool, args)!;
    Wait(task);
    return JsonNode.Parse(task.Result)!;
}

/// <summary>每次创建独立会话，按本地原生文件路径打开样本，防止缓存掩盖写回错误。</summary>
(WorkbenchViewModel vm, object query, object action) Open(string? expected, bool beforeInsert = false)
{
    var runtime = Create("WorkbenchRuntime", null, true, false, CancellationToken.None);
    var workspace = (ModelWorkspaceViewModel)runtime.GetType().GetProperty("Workspace")!.GetValue(runtime)!;
    var open = typeof(WorkbenchViewModel).GetMethod("OpenModelPathAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
    Wait((Task)open.Invoke(workspace.ActiveDocument, [path])!);
    var vm = workspace.ActiveDocument!;
    var item = vm.CurrentDocument.DataItems.SingleOrDefault(d => d.Code == code);
    var fields = vm.CurrentDocument.ConceptualEntities.Single().Attributes;
    Check(fields[0].IsPrimaryIdentifier && vm.CurrentDocument.DataItems[0].DefaultValue == "7", "原主标识或默认值丢失");
    if (beforeInsert) Check(item == null && fields.Count == 1, "新增前样本不符");
    else Check(item is { RawDataType: "N1,0", Precision: 1, Scale: 0, Comment: "业务备注" } && item.DefaultValue == expected
        && fields[1].IsMandatory && fields[1].DataItemId == item.Id, "重开后属性信息不符");
    var files = Create("Models.ModelFiles", Create("Workspace.WorkspaceFiles", dir.FullName));
    return (vm, Create("Tools.WorkbenchQueryTools", runtime), Create("Tools.WorkbenchActionTools", runtime, files, new ModelValidator()));
}

/// <summary>只允许目标数据项的默认值变化，比较整个 XML 结构，包括未建模扩展和原始引用。</summary>
void Save(WorkbenchViewModel vm, string? expected)
{
    Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
    Check(!vm.HasUnsavedChanges && !vm.IsFileMessageOpen, "原生保存失败 " + vm.FileMessageText);
    var xml = XDocument.Load(path);
    var target = xml.Descendants(XName.Get("DataItem", "object")).Single(e => (string?)e.Attribute("Id") == "d2");
    var value = target.Elements(XName.Get("DefaultValue", "attribute")).SingleOrDefault();
    Check(value?.Value == expected, "默认值未正确写入或清空");
    value?.Remove();
    Check(XNode.DeepEquals(xml.Root, XDocument.Parse(sample).Root), "默认值之外的原生内容发生变化");
}

try
{
    File.WriteAllText(path, sample);
    var (vm, query, action) = Open(null);
    vm.SelectedCdmEntityId = vm.CurrentDocument.ConceptualEntities.Single().Id;
    vm.EditConceptualAttributesCommand.Execute(null);
    var sheet = (ConceptualEntityPropertiesViewModel)vm.ObjectProperties!;
    sheet.SelectedAttribute = sheet.Attributes.Single(a => a.Code == code);
    var view = new ConceptualEntityPropertiesView { DataContext = sheet };
    var window = new Window { Content = view, Width = 1120, Height = 820 };
    window.Show();
    Dispatcher.UIThread.RunJobs();
    var input = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "DefaultValueBox" && t.IsEffectivelyVisible);
    input.SetCurrentValue(TextBox.TextProperty, "0");
    Dispatcher.UIThread.RunJobs();
    Check(sheet.HasUnsavedDraft && sheet.SelectedAttribute.DefaultValue == "0", "界面输入未绑定");
    const string row = "active.ObjectProperties.SelectedAttribute";
    var info = Call(query, "Inspect", CancellationToken.None, row, "DefaultValue", 0, 10)["items"]![0]!;
    Check((bool)info["editable"]! && (string?)info["value"] == "0", "MCP 未发现可写的草稿默认值");
    sheet.ApplyCommand.Execute(null);
    Check(!sheet.HasUnsavedDraft && sheet.SelectedAttribute.DefaultValue == "0", "应用后默认值丢失");
    Save(vm, "0");
    var state = Call(query, "Read", CancellationToken.None, "/dataItems/1", null);
    Call(action, "Set", (string)state["revision"]!, row, "DefaultValue", new JsonObject { ["value"] = "" }, CancellationToken.None);
    sheet.AcceptCommand.Execute(null);
    window.Close();
    Save(vm, null);
    Console.WriteLine("PASS UI + MCP inspect/set + native save/clear");

    (vm, query, action) = Open(null);
    /// <summary>每次从当前工具读取最新票据和数据项，避免跨编辑复用旧对象。</summary>
    JsonNode Read() => Call(query, "Read", CancellationToken.None, "/dataItems/1", null);

    /// <summary>验证单字段补丁实际提交并立即反映到 MCP 的模型视图。</summary>
    void Patch(string op, string? text)
    {
        var change = new JsonObject { ["op"] = op, ["path"] = "/dataItems/1/defaultValue" };
        if (text != null) change["value"] = text;
        var result = Call(action, "Patch", (string)Read()["revision"]!, new JsonArray(change), CancellationToken.None, true, null);
        Check((bool)result["changed"]! && (string?)Read()["value"]!["defaultValue"] == text, "MCP 回读不符 " + op);
    }
    Check(!Read()["value"]!.AsObject().ContainsKey("defaultValue"), "未设置时应省略默认值");
    Patch("add", "0");
    vm.UndoCommand.Execute(null);
    Check(Read()["value"]!["defaultValue"] == null, "撤销失败");
    vm.RedoCommand.Execute(null);
    Save(vm, "0");
    (vm, query, action) = Open("0");
    Check((string?)Read()["value"]!["defaultValue"] == "0", "MCP 重开未读到零");
    Console.WriteLine("PASS MCP add + undo/redo + save/reopen");

    Patch("replace", "'A&B<>'");
    Save(vm, "'A&B<>'");
    (vm, query, action) = Open("'A&B<>'");
    Patch("remove", null);
    Save(vm, null);
    Open(null);
    Console.WriteLine("PASS MCP replace/remove + XML escaping + reopen");

    File.WriteAllText(path, sample.Replace("<a:Extension>", "<a:DefaultValue/><a:Extension>"));
    (vm, query, action) = Open(null);
    Patch("add", "0");
    Save(vm, "0");
    Open("0");
    Console.WriteLine("PASS native empty element reuse");

    // 从仅有主键的样本开始，按实际操作一次提交数据项和实体绑定，验证新增定义的 Ref 映射。
    var original = XDocument.Parse(sample);
    original.Descendants().Where(e => (string?)e.Attribute("Id") is "d2" or "a2").Remove();
    File.WriteAllText(path, original.ToString());
    (vm, query, action) = Open(null, beforeInsert: true);
    var revision = Call(query, "Read", CancellationToken.None, "/dataItems", null)["revision"];
    var changes = JsonNode.Parse("""
        [
          {"op":"add","path":"/dataItems/-","value":{"id":"flag","displayName":"启用标志","code":"ENABLED_FLAG",
             "logicalType":"Decimal","rawDataType":"N1,0","precision":1,"scale":0,"defaultValue":"0","comment":"业务备注"}},
          {"op":"add","path":"/conceptualEntities/0/attributes/-","value":{"dataItemId":"flag","isMandatory":true}}
        ]
        """)!.AsArray();
    Call(action, "Patch", (string)revision!, changes, CancellationToken.None, true, null);
    Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
    Check(!vm.HasUnsavedChanges && !vm.IsFileMessageOpen, "新增绑定保存失败 " + vm.FileMessageText);
    Open("0");
    Console.WriteLine("PASS MCP create item + mandatory attribute in one patch");
}
finally
{
    dir.Delete(true);
}
