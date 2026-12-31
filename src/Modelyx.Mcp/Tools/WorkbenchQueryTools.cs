using System.ComponentModel;
using System.Text.Json.Nodes;
using Modeling.Persistence.Serialization;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Modelyx.Mcp.Tools;

/// <summary>可读工作台会话，独立进程和桌面宿主遵守相同的数据边界。</summary>
internal sealed class WorkbenchQueryTools(WorkbenchRuntime runtime)
{
    [McpServerTool(Name = "workbench_status", ReadOnly = true, OpenWorld = false)]
    [Description("查看连接模式、授权、当前页签、图纸和版本票据 revision。所有编辑前核对目标，操作后使用新票据。")]
    public Task<string> Status(CancellationToken cancellationToken) =>
        runtime.RunAsync(() => Task.FromResult<JsonNode?>(runtime.Status()), cancellationToken);

    [McpServerTool(Name = "workbench_commands", ReadOnly = true, OpenWorld = false)]
    [Description("搜索所有工作台命令及所属页面，包含暂未打开的表单。使用 workbench_inspect 核对当前路径和参数。")]
    public Task<string> Catalog(CancellationToken cancellationToken, string filter = "", int offset = 0, int limit = 50) =>
        runtime.RunAsync(() => Task.FromResult<JsonNode?>(new WorkbenchSurface(runtime).Commands(filter,
            Math.Max(offset, 0), Math.Clamp(limit, 1, 120))), cancellationToken);

    [McpServerTool(Name = "workbench_inspect", ReadOnly = true, OpenWorld = false)]
    [Description("发现工作台可用命令、属性及集合。path 可为 active、workspace、team 或 active.Diagrams.0 等。用 filter 按名字搜索，例如 Command、Table、Canvas、Diff、Reuse。命令参数用标量、画布请求或对象引用。")]
    public Task<string> Inspect(CancellationToken cancellationToken, string path = "active", string filter = "", int offset = 0, int limit = 50) =>
        runtime.RunAsync(() => Task.FromResult(new WorkbenchSurface(runtime).Inspect(path, filter,
            Math.Max(offset, 0), Math.Clamp(limit, 1, 120))), cancellationToken);

    [McpServerTool(Name = "workbench_model", ReadOnly = true, OpenWorld = false)]
    [Description("读取模型 JSON 或子树。tab 可指定 workbench_status 返回的页签 index，默认当前页。pointer 是 JSON Pointer，例如 /tables/0/columns。省略返回整个模型。CDM 实体属性通过 dataItemId 引用 /dataItems 中的共享数据项，defaultValue 是可选字符串，未设置时省略。")]
    public Task<string> Read(CancellationToken cancellationToken, string pointer = "", int? tab = null) =>
        runtime.RunAsync(() =>
        {
            var target = runtime.Target(tab);
            var root = JsonNode.Parse(new JsonDocumentSerializer().SerializeToJson(target.CurrentDocument))!;
            root.AsObject().Remove("nativeModelXml");
            var value = ModelPatch.Read(root, pointer);
            return Task.FromResult<JsonNode?>(new JsonObject { ["revision"] = runtime.RevisionOf(target), ["value"] = value?.DeepClone() });
        }, cancellationToken);
}
