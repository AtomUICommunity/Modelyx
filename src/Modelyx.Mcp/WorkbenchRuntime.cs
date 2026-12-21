using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Avalonia.Threading;
using Modeling.Workbench.ViewModels;
using ModelContextProtocol;

namespace Modelyx.Mcp;

/// <summary>一个服务拥有一个工作台。串行执行工具，桌面只在 UI 线程读取和变更当前窗口。</summary>
internal sealed class WorkbenchRuntime(ModelWorkspaceViewModel? desktop, bool edit, bool team, CancellationToken stopped = default)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConditionalWeakTable<object, string> _ids = new();
    private ModelWorkspaceViewModel? _local;
    public bool Edit => edit;
    public bool Team => team;
    public bool Desktop => desktop is not null;

    private static ModelWorkspaceViewModel CreateLocal()
    {
        var workspace = WorkbenchViewModel.CreateWorkspace(new LocalPlatform(), null);
        workspace.ActiveDocument!.ActivateDocumentCommand.Execute(null);
        return workspace;
    }

    public ModelWorkspaceViewModel Workspace => desktop ?? (_local ??= CreateLocal());
    public WorkbenchViewModel Active => Workspace.ActiveDocument ?? throw new McpException("未打开工作台。");

    /// <summary>文档实例与快照共同决定编辑票据，同 ID 的副本互不通用。</summary>
    public string Revision => Id(Active) + "." + Id(Active.CurrentDocument);
    private string Id(object key) => _ids.GetValue(key, _ => Guid.NewGuid().ToString("N"));

    public JsonObject Status()
    {
        var vm = Active;
        return new JsonObject
        {
            ["mode"] = Desktop ? "desktop" : "standalone", ["edit"] = Edit, ["team"] = Team, ["revision"] = Revision,
            ["mcpVersion"] = typeof(WorkbenchRuntime).Assembly.GetName().Version!.ToString(3),
            ["document"] = vm.DocumentTabBadgeTitle, ["diagram"] = vm.ActiveDiagramId, ["dirty"] = vm.HasUnsavedChanges,
            ["status"] = vm.StatusMessage, ["error"] = vm.ModelGenerationError, ["differences"] = vm.DiffItems.Count,
            ["teamStatus"] = Team ? Workspace.Team.Status : null, ["teamSignedIn"] = Team && Workspace.Team.IsSignedIn,
            ["tabs"] = new JsonArray(Workspace.Documents.Select((doc, index) => new JsonObject
            {
                ["index"] = index, ["label"] = doc.DocumentTabBadgeTitle, ["active"] = doc == vm
            }).ToArray())
        };
    }

    /// <summary>权限在排队之后检查。未授权团队时，窗口存在团队工作副本就暂停自动化，防止对象树和跨文档命令泄漏数据。</summary>
    public async Task<string> RunAsync(Func<Task<JsonNode?>> action, CancellationToken ct, string? revision = null)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct, stopped);
        await _gate.WaitAsync(cancel.Token);
        try
        {
            async Task<string> Run()
            {
                cancel.Token.ThrowIfCancellationRequested();
                if (!Team && (Workspace.Team.IsOpen || Workspace.Documents.Any(d => d.IsTeamDocument)))
                    throw new McpException("请先关闭团队面板和团队文档，或在桌面重新启用并授权团队访问。");
                if (revision is not null && (!Edit || revision != Revision))
                    throw new McpException("工作台或版本已变化，请重新调用 workbench_status 并核对目标。");
                return (await action())?.ToJsonString() ?? "null";
            }
            return Desktop ? await Dispatcher.UIThread.InvokeAsync(Run) : await Run();
        }
        catch (McpException) { throw; }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { throw new McpException("操作失败，请检查当前工作台状态、输入参数和模型约束。"); }
        finally { _gate.Release(); }
    }
}
