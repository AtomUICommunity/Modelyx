using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;
using Modeling.Persistence.Serialization;
using Modeling.ModelXml.Parsing;
using ModelContextProtocol;
using Modelyx.Mcp.Workspace;

namespace Modelyx.Mcp.Models;

/// <summary>将工作区模型文件交给工作台使用的 JSON 序列化器和 XML 导入器。</summary>
internal sealed class ModelFiles
{
    private readonly WorkspaceFiles _workspace;
    private readonly JsonDocumentSerializer _serializer = new();
    private readonly MultiModelXmlImporter _importer = new();

    /// <summary>绑定本次服务进程的工作区文件访问器。</summary>
    /// <param name="workspace">读写受限于配置目录的文件访问器。</param>
    public ModelFiles(WorkspaceFiles workspace)
    {
        _workspace = workspace;
    }

    /// <summary>判断扩展名是否属于工作台支持的独立模型文件。</summary>
    /// <param name="path">文件名或相对路径。</param>
    /// <returns>可由原生序列化器或 导入器读取时返回真。</returns>
    public static bool IsModelFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is
            ".json" or ".xml" or ".pdm" or ".cdm" or ".ldm" or ".bpm" or ".oom" or ".prj"
            or ".xsm" or ".eam" or ".dmm" or ".rqm";

    /// <summary>解析模型文件，保留加载、迁移及兼容性诊断。</summary>
    /// <param name="path">工作区内的模型路径。</param>
    /// <param name="cancellationToken">用于取消文件读取和解析前检查的令牌。</param>
    /// <returns>可用的统一模型文档及诊断。</returns>
    /// <exception cref="McpException">路径类型不支持或解析未获得可用模型。</exception>
    public async Task<LoadedModel> LoadAsync(string path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path) || !IsModelFile(path))
        {
            throw new McpException("请选择 Modelyx JSON 或受支持的 XML 模型文件。");
        }

        string content = await _workspace.ReadAsync(path, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            return ParseJson(content);
        }

        PdmImportResult imported = _importer.ImportFromXml(content, path);
        return GetLoadedModel(imported.Document, imported.Diagnostics, isFutureVersion: false);
    }

    /// <summary>用原生模型规则解析客户端提交的 JSON，并检查对象结构和引用。</summary>
    /// <param name="json">符合 Modelyx 原生模型结构的完整 JSON。</param>
    /// <returns>完成架构版本处理的文档及诊断。</returns>
    public LoadedModel ParseJson(string json)
    {
        DocumentLoadResult result = _serializer.DeserializeFromJson(json);
        return GetLoadedModel(result.Document, result.Diagnostics, result.IsFutureSchemaVersion);
    }

    /// <summary>把可用模型按当前工作台格式写成新的 JSON 文件。</summary>
    /// <param name="path">目标 JSON 相对路径，父目录须存在。</param>
    /// <param name="model">待保存的文档及加载状态。</param>
    /// <param name="cancellationToken">提交文件之前生效的取消令牌。</param>
    /// <exception cref="McpException">输入架构包含当前版本无法安全保存的字段，或输出路径无效。</exception>
    public Task SaveNewAsync(string path, LoadedModel model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException("输出必须是新的 Modelyx .json 文件。");
        }

        // 兼容模式只能分析已知字段，保存会丢失新版本独有的结构。
        if (model.IsFutureVersion)
        {
            throw new McpException("当前 Modelyx 版本无法完整保存此模型。请使用支持该模型架构版本的服务。");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return _workspace.WriteNewAsync(path, _serializer.SerializeToJson(model.Document), cancellationToken);
    }

    /// <summary>将解析器的失败诊断转换为 MCP 工具错误，保留可读的诊断代码。</summary>
    /// <param name="document">解析器返回的文档，失败时为空。</param>
    /// <param name="diagnostics">解析器的版本、内容和引用诊断。</param>
    /// <param name="isFutureVersion">是否按兼容模式读取了未来架构。</param>
    /// <returns>后续工具可使用的模型和加载诊断。</returns>
    private static LoadedModel GetLoadedModel(ModelDocument? document, IReadOnlyList<ModelDiagnostic> diagnostics,
        bool isFutureVersion)
    {
        if (document is null)
        {
            var details = diagnostics.OrderByDescending(item => item.Severity).Take(3)
                .Select(item => $"{item.Code} {item.Message}");
            throw new McpException($"无法打开模型。{string.Join("  ", details)}");
        }

        return new LoadedModel(document, diagnostics, isFutureVersion);
    }
}
