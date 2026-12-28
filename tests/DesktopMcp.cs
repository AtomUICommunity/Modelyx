#:project ../src/Modelyx.Mcp/Modelyx.Mcp.csproj
#:package Avalonia.Headless@12.2.2
// dotnet run --file tests/DesktopMcp.cs
using System.IO.Pipes;
using System.Reflection;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Modeling.Application.Samples;
using Modeling.Persistence.Serialization;
using Modeling.Workbench.Bootstrap;
using Modeling.Workbench.Localization;
using Modeling.Workbench.Services;
using Modeling.Workbench.ViewModels;
using Modelyx.Mcp;

AppBuilder.Configure(() => new Modeling.Workbench.App())
    .UseHeadless(new AvaloniaHeadlessPlatformOptions()).ConfigureAtomUIWorkbench().SetupWithoutStarting();
var settings = Directory.CreateTempSubdirectory("Modelyx-mcp-");
Environment.SetEnvironmentVariable("MODELYX_SETTINGS_DIR", settings.FullName);
var platform = new AvaloniaPlatformService(() => null);
var workspace = WorkbenchViewModel.CreateWorkspace(platform, null);
var pipeName = "modelyx-tests-" + Guid.NewGuid().ToString("N");
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
var ct = timeout.Token;
var pipes = new Dictionary<McpClient, NamedPipeClientStream>();

/// <summary>测试监听端只接受随机管道上的客户端，避免影响用户正在使用的服务。</summary>
DesktopMcpServer Server() => (DesktopMcpServer)Activator.CreateInstance(typeof(DesktopMcpServer),
    BindingFlags.Instance | BindingFlags.NonPublic, null, [pipeName], null)!;

/// <summary>通过真实管道完成 MCP 初始化，两个客户端各用自己的请求编号和生命周期。</summary>
async Task<McpClient> Connect()
{
    var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    await pipe.ConnectAsync(5000, ct);
    var client = await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe), cancellationToken: ct);
    pipes.Add(client, pipe);
    return client;
}

/// <summary>检查返回帧中的工具错误标识，便于区分业务拒绝和协议层异常。</summary>
async Task<string> Call(McpClient client, string name, Dictionary<string, object?>? input = null, bool error = false)
{
    var result = await client.CallToolAsync(name, input, cancellationToken: ct);
    string text = string.Join("", result.Content.OfType<TextContentBlock>().Select(item => item.Text));
    if ((result.IsError == true) != error) throw new InvalidOperationException(name + " " + text);
    return text;
}

/// <summary>通过真实管道向指定页签提交单条字符串字段操作，并核对成功或拒绝状态。</summary>
/// <param name="client">提交补丁的独立客户端。</param>
/// <param name="revision">读取目标模型时取得的票据。</param>
/// <param name="path">字段的 JSON Pointer。</param>
/// <param name="value">待写入或比较的字段值。</param>
/// <param name="tab">从零开始的页签下标。</param>
/// <param name="error">为真时预期工具拒绝本次操作。</param>
/// <param name="op">测试、替换或新增字段的操作名称。</param>
/// <returns>供后续核对版本和差异标记的工具响应。</returns>
Task<string> Patch(McpClient client, string revision, string path, string value, int tab, bool error = false, string op = "replace") =>
    Call(client, "workbench_patch", new()
    {
        ["tab"] = tab, ["revision"] = revision, ["apply"] = true,
        ["changes"] = new JsonArray(new JsonObject { ["op"] = op, ["path"] = path, ["value"] = value })
    }, error);

/// <summary>从指定页签获取快照票据，不改变活动页签。</summary>
async Task<string> Revision(McpClient client, int tab) =>
    JsonNode.Parse(await Call(client, "workbench_model", new() { ["tab"] = tab }))!["revision"]!.GetValue<string>();

/// <summary>在已保存的后台页签制造可重做的修改，验证测试、等值写入及批内抵消都不占用历史记录。</summary>
/// <param name="client">连接当前窗口的可编辑客户端。</param>
/// <returns>完成管道调用并实际重做、撤销一次原修改的任务。</returns>
async Task CheckUnchangedPatch(McpClient client)
{
    var doc = workspace.Documents[0];
    string name = doc.CurrentDocument.DisplayName;
    await Patch(client, await Revision(client, 0), "/displayName", "redo me", 0);
    doc.UndoCommand.Execute(null);
    string revision = await Revision(client, 0);
    foreach (string op in new[] { "test", "replace" })
    {
        string response = await Patch(client, revision, "/displayName", name, 0, op: op);
        if (JsonNode.Parse(response)!["changed"]!.GetValue<bool>()) throw new Exception(op + " 误报内容变化");
    }
    await Call(client, "workbench_patch", new()
    {
        ["tab"] = 0, ["revision"] = revision, ["apply"] = true,
        ["changes"] = new JsonArray(
            new JsonObject { ["op"] = "replace", ["path"] = "/displayName", ["value"] = "temporary" },
            new JsonObject { ["op"] = "replace", ["path"] = "/displayName", ["value"] = name })
    });
    if (doc.HasUnsavedChanges || doc.CanUndo || !doc.CanRedo || revision != await Revision(client, 0))
        throw new Exception("无变化的补丁改变了保存状态、版本或历史记录");
    doc.RedoCommand.Execute(null);
    if (doc.CurrentDocument.DisplayName != "redo me") throw new Exception("原编辑无法重做");
    doc.UndoCommand.Execute(null);
}

/// <summary>用真实桌面打开流程加载临时模型，验证跨项目切换时已建立的连接不需要重启。</summary>
async Task Open(string file)
{
    var path = Path.Combine(settings.CreateSubdirectory(file).FullName, file + ".json");
    File.WriteAllText(path, new JsonDocumentSerializer().SerializeToJson(SampleModelFactory.CreateBlankDocument()));
    await (Task)typeof(WorkbenchViewModel).GetMethod("OpenModelPathAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(workspace.ActiveDocument, [path])!;
}

/// <summary>通过桌面目录导入 PRJ 和子目录成员，确认切换成员后仍以项目根目录为文件范围。</summary>
async Task CheckProject(McpClient client)
{
    var directory = settings.CreateSubdirectory("project");
    var member = directory.CreateSubdirectory("models");
    File.WriteAllText(Path.Combine(member.FullName, "member.pdm"),
        """<Model xmlns:o="object" xmlns:a="attribute"><o:Model Id="o1"><a:Name>Member</a:Name></o:Model></Model>""");
    File.WriteAllText(Path.Combine(directory.FullName, "root.prj"), """
        <Model xmlns:o="object" xmlns:c="collection" xmlns:a="attribute">
          <o:Project Id="o2"><a:Name>Project</a:Name><c:Folders><o:ProjectFolder Id="o3">
            <a:Name>Models</a:Name><c:ModelsAndFiles>
            <o:ModelDocument Id="o4"><a:Name>Member</a:Name><a:Location>models/member.pdm</a:Location></o:ModelDocument>
            </c:ModelsAndFiles></o:ProjectFolder></c:Folders></o:Project>
        </Model>
        """);
    using var files = new DesktopProjectDirectory(directory.FullName);
    int count = workspace.Documents.Count;
    await (Task)typeof(WorkbenchViewModel).GetMethod("LoadDirectoryProjectAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(workspace.ActiveDocument, [files, "project/root.prj"])!;
    if (workspace.Documents.Count != count + 2) throw new Exception("工程成员未加载");
    workspace.ActiveDocument = workspace.Documents[^1];
    if (workspace.ActiveDocument.GetAutomationDirectory() != directory.FullName ||
        !(await Call(client, "list_models")).Contains("root.prj")) throw new Exception("成员未沿用 PRJ 目录");
}

/// <summary>模拟开启偏好、重启、授权、并发、断线和撤销授权。</summary>
async Task Exercise()
{
    var ai = workspace.Ai;
    Console.WriteLine("Checking read-only startup");
    var previous = new DesktopMcpViewModel(workspace);
    previous.Attach(Server(), platform, settings.FullName);
    previous.StartIfEnabled();
    if (previous.IsRunning) throw new Exception("默认开启了监听");
    previous.AutoStart = true;
    ai.Attach(Server(), platform, settings.FullName);
    ai.StartIfEnabled();
    if (!ai.IsRunning || ai.AllowEdit || ai.AllowTeam) throw new Exception("自启异常 " + ai.Feedback);
    await using (var reader = await Connect())
    {
        if ((await reader.ListToolsAsync(cancellationToken: ct)).Any(t => t.Name == "workbench_patch"))
            throw new Exception("只读连接暴露了编辑工具");
        await Call(reader, "workbench_status");
        await Call(reader, "list_models", error: true);
        pipes[reader].Dispose();
    }
    ai.StopCommand.Execute(null);
    Console.WriteLine("Checking saved edit permission on automatic startup");
    previous.AllowEdit = previous.AllowTeam = true;
    previous.StartCommand.Execute(null);
    if (!previous.IsRunning) throw new Exception(previous.Feedback);
    previous.StopCommand.Execute(null);
    if (!previous.AllowEdit || previous.AllowTeam) throw new Exception("停止后编辑或团队设置错误");
    ai = new DesktopMcpViewModel(workspace);
    ai.Attach(Server(), platform, settings.FullName);
    ai.StartIfEnabled();
    if (!ai.IsRunning || !ai.AllowEdit || ai.AllowTeam) throw new Exception("自启未正确恢复编辑权限 " + ai.Feedback);
    ai.AutoStart = false;
    if (!ai.IsRunning || File.Exists(Path.Combine(settings.FullName, "mcp.autostart"))) throw new Exception(ai.Feedback);
    await using var a = await Connect();
    await using (var b = await Connect())
    {
        Console.WriteLine("Checking multiple connections and project folders");
        if (ai.Status != UiText.Format("McpConnected", 2)) throw new Exception(ai.Status);
        await Open("one");
        if (!(await Call(a, "list_models")).Contains("one.json")) throw new Exception("未识别首个模型目录");
        await Open("two");
        string files = await Call(a, "list_models");
        if (!files.Contains("two.json") || files.Contains("one.json")) throw new Exception("目录未跟随活动页签");
        await Call(b, "list_models", new() { ["directory"] = ".." }, true);
        Console.WriteLine("Checking unchanged patches and redo");
        await CheckUnchangedPatch(a);
        string revision = await Revision(a, 0);
        Console.WriteLine("Checking parallel edits");
        if (revision != await Revision(b, 0)) throw new Exception("版本不一致");
        await Task.WhenAll(Patch(a, revision, "/displayName", "alpha", 0),
            Patch(b, revision, "/diagrams/0/name", "beta", 0));
        var model = workspace.Documents[0].CurrentDocument;
        if (model.DisplayName != "alpha" || model.Diagrams[0].Name != "beta") throw new Exception("并发修改丢失");
        await Patch(a, revision, "/displayName", "conflict", 0, true);
        await Patch(b, revision, "/displayName", "wrong-tab", 1, true);
        // 新建图纸未指定 Code。允许 add 与不相关的名称修改合并，拒绝拼写错误、缺失字段替换和旧票据覆盖。
        Console.WriteLine("Checking omitted model fields");
        string beforeAdd = await Revision(a, 0);
        await Patch(a, beforeAdd, "/diagrams/0/Code", "typo", 0, error: true, op: "add");
        await Patch(a, beforeAdd, "/diagrams/0/code", "missing", 0, error: true);
        string added = await Patch(a, revision, "/diagrams/0/code", "D01", 0, op: "add");
        await Patch(b, beforeAdd, "/diagrams/0/code", "D02", 0, error: true, op: "add");
        var diagram = workspace.Documents[0].CurrentDocument.Diagrams[0];
        if (!JsonNode.Parse(added)!["changed"]!.GetValue<bool>() || diagram.Code != "D01" || diagram.Name != "beta")
            throw new Exception("补充图纸代码时未保留正确的并发修改");
        var first = await Revision(a, 0);
        var second = await Revision(b, 1);
        await Task.WhenAll(Patch(a, first, "/displayName", "left", 0), Patch(b, second, "/displayName", "right", 1));
        if (workspace.Documents[0].CurrentDocument.DisplayName != "left" ||
            workspace.ActiveDocument != workspace.Documents[1] || workspace.ActiveDocument!.CurrentDocument.DisplayName != "right")
            throw new Exception("跨页签写入错误");
        Console.WriteLine("Closing second connection");
        pipes[b].Dispose();
    }
    while (ai.Status != UiText.Format("McpConnected", 1)) await Task.Delay(10, ct);
    Console.WriteLine("Checking reconnect");
    await Call(a, "workbench_status");
    await using var c = await Connect();
    await Call(c, "workbench_status");
    Console.WriteLine("Checking PRJ member root");
    await CheckProject(c);
    Console.WriteLine("Checking restart");
    ai.StopCommand.Execute(null);
    ai.StartCommand.Execute(null);
    if (!ai.IsRunning) throw new Exception("未能立即重启 " + ai.Feedback);
    await using var fresh = await Connect();
    if (JsonNode.Parse(await Call(fresh, "workbench_status"))!["edit"]!.GetValue<bool>() != true)
        throw new Exception("手动重启丢失编辑权限");
    ai.StopCommand.Execute(null);
    Console.WriteLine("Checking persisted revocation");
    ai.AllowEdit = false;
    ai.AutoStart = true;
    var restored = workspace.Ai;
    restored.Attach(Server(), platform, settings.FullName);
    restored.StartIfEnabled();
    if (!restored.IsRunning || restored.AllowEdit || restored.AllowTeam) throw new Exception("未恢复只读启动");
    await using var readOnly = await Connect();
    if ((await readOnly.ListToolsAsync(cancellationToken: ct)).Any(t => t.Name == "workbench_patch"))
        throw new Exception("取消编辑后仍然暴露写入工具");
    Console.WriteLine("Desktop MCP OK");
}

try
{
    var run = Exercise();
    while (!run.IsCompleted)
    {
        Dispatcher.UIThread.RunJobs();
        ct.ThrowIfCancellationRequested();
        Thread.Sleep(5);
    }
    run.GetAwaiter().GetResult();
}
finally
{
    workspace.Ai.StopCommand.Execute(null);
    foreach (var pipe in pipes.Values) pipe.Dispose();
    settings.Delete(recursive: true);
}
