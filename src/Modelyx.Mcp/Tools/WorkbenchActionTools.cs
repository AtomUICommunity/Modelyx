using System.ComponentModel;
using System.Text.Json.Nodes;
using Modeling.Application.Diagnostics;
using Modeling.Application.Diff;
using Modeling.Application.Validation;
using Modeling.Persistence.Serialization;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Modelyx.Mcp.Models;

namespace Modelyx.Mcp.Tools;

/// <summary>授权后才注册。所有编辑均以工作区当前快照为前置条件，不接受自行提供的运行时类型或任意脚本调用。</summary>
internal sealed class WorkbenchActionTools(WorkbenchRuntime runtime, ModelFiles files, IModelValidator validator)
{
    [McpServerTool(Name = "workbench_open", ReadOnly = false, Destructive = false, OpenWorld = false)]
    [Description("将授权目录内的 JSON 或原生模型文件打开到独立可编辑页签，不覆盖原文件。")]
    public async Task<string> Open(string revision, string path, CancellationToken cancellationToken)
    {
        var model = await files.LoadAsync(path, cancellationToken);
        if (model.IsFutureVersion) throw new McpException("更高架构版本的模型只可分析。");
        return await runtime.RunAsync(() =>
        {
            runtime.Active.OpenAutomationCopy(model.Document);
            return Task.FromResult<JsonNode?>(runtime.Status());
        }, cancellationToken, revision);
    }

    [McpServerTool(Name = "workbench_compare", ReadOnly = false, Destructive = false, OpenWorld = false)]
    [Description("在当前 PDM 与授权目录中的模型之间预览差异。查看 active.DiffItems 后勾选需要的变更，再执行 ApplySelectedDiffChangesCommand。")]
    public async Task<string> Compare(string revision, string path, CancellationToken cancellationToken, DiffMatchStrategy strategy = DiffMatchStrategy.ByStableId)
    {
        var model = await files.LoadAsync(path, cancellationToken);
        if (model.IsFutureVersion) throw new McpException("高版本模型不可合并。");
        return await runtime.RunAsync(() =>
        {
            runtime.Active.PreviewAutomationDiff(model.Document, strategy);
            return Task.FromResult<JsonNode?>(runtime.Status());
        }, cancellationToken, revision);
    }

    [McpServerTool(Name = "workbench_save", ReadOnly = false, Destructive = false, OpenWorld = false)]
    [Description("将当前模型副本保存为授权目录内新的 .json 文件。已有文件不会覆盖，写回原件需在工作台中确认。")]
    public Task<string> Save(string revision, string outputPath, CancellationToken cancellationToken) =>
        runtime.RunAsync(async () =>
        {
            await files.SaveNewAsync(outputPath, new(runtime.Active.CurrentDocument.Clone(), [], false), cancellationToken);
            return new JsonObject { ["outputPath"] = outputPath, ["state"] = runtime.Status() };
        }, cancellationToken, revision);

    /// <summary>在目标页签上预览或提交整批操作，只有内容改变时才建立一条可撤销命令。</summary>
    /// <param name="revision">客户端读取模型时的版本票据，用于检测并发修改。</param>
    /// <param name="changes">按顺序作用于同一份模型副本的 JSON Patch 操作。</param>
    /// <param name="cancellationToken">排队或开始执行之前取消本次调用。</param>
    /// <param name="apply">为真时提交通过校验的改动，否则仅预览。</param>
    /// <param name="tab">从零开始的目标页签索引，省略时使用当前页签。</param>
    /// <returns>包含提交模式、操作数、实际内容差异和最新页签状态的 JSON。</returns>
    /// <exception cref="McpException">票据、操作或模型无效，或者并发修改发生冲突。</exception>
    [McpServerTool(Name = "workbench_patch", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description("编辑模型的表、列、键、关系或图形。传入 workbench_model 的 revision 和相同的 tab（默认当前页）。changes 为 JSON Patch 数组，支持 test、add、replace、remove。可用 add 补充省略的可选属性。例如在 /dataItems/0/defaultValue 写入字符串 \"0\" 设置 CDM 共享默认值，remove 清空。默认预览，apply=true 整批提交。changed 表示补丁是否产生内容差异，无差异时保留版本和撤销记录。自动合并不冲突的并发修改，冲突时请重新读取。")]
    public Task<string> Patch(string revision, JsonArray changes, CancellationToken cancellationToken, bool apply = false, int? tab = null) =>
        runtime.RunAsync(() =>
        {
            var vm = runtime.Target(tab);
            var original = runtime.PatchBase(vm, revision);
            var current = vm.CurrentDocument;
            var serializer = new JsonDocumentSerializer();
            var snapshot = JsonNode.Parse(serializer.SerializeToJson(current))!;
            var root = snapshot.DeepClone();
            ModelPatch.Apply(root, changes, original is null ? null : JsonNode.Parse(serializer.SerializeToJson(original)));
            // 与合并前的最新模型比较，不能把其他客户端已经提交的变化算成本次修改。
            bool changed = !JsonNode.DeepEquals(snapshot, root);
            if (changed)
            {
                var updated = files.ParseJson(root.ToJsonString());
                var baseline = validator.Validate(current).Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(d => (d.Code, d.TargetObjectId, d.Message)).ToHashSet();
                var errors = updated.Diagnostics.Concat(validator.Validate(updated.Document)).Where(d =>
                    d.Severity == DiagnosticSeverity.Error && !baseline.Contains((d.Code, d.TargetObjectId, d.Message))).ToArray();
                if (errors.Length > 0) throw new McpException("变更未应用。 " + string.Join(" / ", errors.Take(4).Select(d => d.Message)));
                if (apply) runtime.ApplyPatch(vm, updated.Document);
            }
            return Task.FromResult<JsonNode?>(new JsonObject
            {
                ["applied"] = apply, ["changes"] = changes.Count, ["changed"] = changed, ["state"] = runtime.Status(vm)
            });
        }, cancellationToken);

    [McpServerTool(Name = "workbench_set", ReadOnly = false, Destructive = true, OpenWorld = false)]
    [Description("修改 workbench_inspect 标记为 editable 的工作台输入。input 为 {value:标量} 或 {ref:路径}，例如 path=active, name=SelectedDiagramTab, input={ref:active.Diagrams.1}。")]
    public Task<string> Set(string revision, string path, string name, JsonObject input, CancellationToken cancellationToken) =>
        runtime.RunAsync(() =>
        {
            new WorkbenchSurface(runtime).Set(path, name, Value(input));
            return Task.FromResult<JsonNode?>(runtime.Status());
        }, cancellationToken, revision);

    [McpServerTool(Name = "workbench_command", ReadOnly = false, Destructive = true, OpenWorld = true)]
    [Description("调用 workbench_inspect 列出的工作台命令。无参省略 input，参数用 {value:标量或画布请求} 或 {ref:已有对象路径}。例如 UndoCommand、OpenGeneratePdmDialogCommand、ConfirmModelGenerationCommand、ApplySelectedDiffChangesCommand。核对返回状态及表单错误，部分操作需桌面手动确认。")]
    public Task<string> Execute(string revision, string command, CancellationToken cancellationToken, string path = "active", JsonObject? input = null) =>
        runtime.RunAsync(async () =>
        {
            await new WorkbenchSurface(runtime).ExecuteAsync(path, command, input is null ? null : Value(input));
            return runtime.Status();
        }, cancellationToken, revision);

    private static JsonNode? Value(JsonObject input) => input.ContainsKey("ref") ? input :
        input.ContainsKey("value") ? input["value"] : throw new McpException("请输入 value 或 ref。");
}
