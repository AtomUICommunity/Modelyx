using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Avalonia.Threading;
using Modeling.Domain.Documents;
using Modeling.Workbench.ViewModels;
using ModelContextProtocol;

namespace Modelyx.Mcp;

/// <summary>一个服务拥有一个工作台。串行执行工具，桌面只在 UI 线程读取和变更当前窗口。</summary>
internal sealed class WorkbenchRuntime(ModelWorkspaceViewModel? desktop, bool edit, bool team, CancellationToken stopped = default)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConditionalWeakTable<object, string> _ids = new();
    private readonly Queue<(string Before, string After, ModelDocument Source)> _patches = new();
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

    /// <summary>在 UI 线程截取本次工具调用的本地工程范围，未保存或无团队授权时不开放文件访问。</summary>
    public string? ProjectDirectory() => Dispatcher.UIThread.Invoke(() =>
        stopped.IsCancellationRequested || !Team && (Workspace.Team.IsOpen || Workspace.Documents.Any(d => d.IsTeamDocument))
            ? null : Workspace.ActiveDocument?.GetAutomationDirectory());

    /// <summary>文档实例与快照共同决定编辑票据，同 ID 的副本互不通用。</summary>
    public string Revision => RevisionOf(Active);

    /// <summary>使用页签实例区分同一模型的副本，使用快照实例区分每次提交。</summary>
    public string RevisionOf(WorkbenchViewModel vm) => Id(vm) + "." + Id(vm.CurrentDocument);

    /// <summary>指定页签时直接操作对应会话，不切换用户正在看的画布。索引变动仍须通过版本检查。</summary>
    public WorkbenchViewModel Target(int? tab) => tab is null ? Active :
        (uint)tab.Value < (uint)Workspace.Documents.Count ? Workspace.Documents[tab.Value]
        : throw new McpException("页签已关闭，请通过 workbench_status 重新核对。");

    /// <summary>只允许沿同一页签连续的 MCP 补丁回溯原版本。人工编辑、撤销、换页签或历史淘汰后必须重新读取。</summary>
    public ModelDocument? PatchBase(WorkbenchViewModel vm, string revision)
    {
        if (!Edit) throw new McpException("未授权编辑。");
        string current = RevisionOf(vm);
        if (current == revision) return null;
        ModelDocument? source = null;
        foreach (var patch in _patches)
        {
            if (patch.Before != revision) continue;
            source ??= patch.Source;
            revision = patch.After;
            if (revision == current) return source;
        }
        throw new McpException("目标或版本已变化，请重新调用 workbench_model 核对。");
    }

    /// <summary>提交成功后保留最近八次补丁的只读旧快照，供同时读取同一版本的客户端做冲突检查。</summary>
    public void ApplyPatch(WorkbenchViewModel vm, ModelDocument updated)
    {
        string before = RevisionOf(vm);
        var source = vm.CurrentDocument;
        vm.ApplyAutomationChanges(updated);
        _patches.Enqueue((before, RevisionOf(vm), source));
        if (_patches.Count > 8) _patches.Dequeue();
    }
    private string Id(object key) => _ids.GetValue(key, _ => Guid.NewGuid().ToString("N"));

    /// <summary>返回指定目标的状态，页签列表的 active 仍指向窗口中实际显示的文档。</summary>
    public JsonObject Status(WorkbenchViewModel? target = null)
    {
        var vm = target ?? Active;
        return new JsonObject
        {
            ["mode"] = Desktop ? "desktop" : "standalone", ["edit"] = Edit, ["team"] = Team, ["revision"] = RevisionOf(vm),
            ["mcpVersion"] = typeof(WorkbenchRuntime).Assembly.GetName().Version!.ToString(3),
            ["document"] = vm.DocumentTabBadgeTitle, ["diagram"] = vm.ActiveDiagramId, ["dirty"] = vm.HasUnsavedChanges,
            ["status"] = vm.StatusMessage, ["error"] = vm.ModelGenerationError, ["differences"] = vm.DiffItems.Count,
            ["teamStatus"] = Team ? Workspace.Team.Status : null, ["teamSignedIn"] = Team && Workspace.Team.IsSignedIn,
            ["tabs"] = new JsonArray(Workspace.Documents.Select((doc, index) => new JsonObject
            {
                ["index"] = index, ["label"] = doc.DocumentTabBadgeTitle, ["active"] = doc == Active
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
