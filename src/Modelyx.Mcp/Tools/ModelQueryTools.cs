using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Modelyx.Mcp.Models;
using Modelyx.Mcp.Tools.Results;
using Modelyx.Mcp.Workspace;

namespace Modelyx.Mcp.Tools;

/// <summary>提供模型文件发现、模型目录摘要和对象读取工具。</summary>
internal sealed class ModelQueryTools(WorkspaceFiles workspace, ModelFiles models)
{
    /// <summary>按相对路径排序列出目录中的模型候选文件和可继续浏览的子目录。</summary>
    /// <param name="directory">相对目录，缺省从模型根目录开始。</param>
    /// <param name="offset">结果分页的起始偏移量。</param>
    /// <param name="limit">最大返回条目数量。</param>
    /// <param name="cancellationToken">取消枚举目录的请求令牌。</param>
    /// <returns>可传入其他工具的路径及分页信息。</returns>
    [McpServerTool(Name = "list_models", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("列出工作区指定目录内的模型候选文件和子目录。返回可用于其他工具的路径，支持分页。")]
    public PageResult<ModelFileEntry> List(
        [Description("工作区相对目录。省略表示根目录。")] string directory = "",
        [Description("从零开始的偏移量。")] int offset = 0,
        [Description("每页条数，范围 1–100。")] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var entries = workspace.List(directory, cancellationToken)
            .Where(entry => entry.IsDirectory || ModelFiles.IsModelFile(entry.Path))
            .OrderBy(entry => entry.Path, StringComparer.Ordinal)
            .Select(entry => new ModelFileEntry(entry.Path, entry.IsDirectory ? "directory" : "model"))
            .ToArray();
        return ToolPage.Create(entries, offset, limit);
    }

    /// <summary>读取模型标识、类别、架构版本、集合统计及文件打开诊断。</summary>
    /// <param name="path">工作区相对模型路径。</param>
    /// <param name="cancellationToken">取消模型加载的请求令牌。</param>
    /// <returns>模型摘要以及供对象查询使用的集合名。</returns>
    [McpServerTool(Name = "inspect_model", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("读取 Modelyx JSON 或受支持的 XML 模型，返回模型类别、方言、对象集合数量及打开文件时的诊断。")]
    public async Task<ModelSummary> InspectAsync(
        [Description("工作区相对模型路径。")] string path,
        CancellationToken cancellationToken = default)
    {
        LoadedModel result = await models.LoadAsync(path, cancellationToken);
        var model = result.Document;
        return new ModelSummary(path, model.Id, model.DisplayName, model.Kind, model.SchemaVersion, model.TargetDialect,
            model.TargetDialectVersion, model.DefaultDiagramId, ModelObjects.Count(model), result.IsFutureVersion, result.Diagnostics);
    }

    /// <summary>按 ID、名称或代码进行不区分大小写的子串检索。</summary>
    /// <param name="path">工作区相对模型路径。</param>
    /// <param name="query">搜索词，留空将列出所选集合中的全部对象。</param>
    /// <param name="collection">可选集合名，由模型摘要返回。</param>
    /// <param name="offset">结果分页的起始偏移量。</param>
    /// <param name="limit">最大返回条目数量。</param>
    /// <param name="cancellationToken">取消加载及扫描对象的请求令牌。</param>
    /// <returns>匹配对象的集合、ID、名称和代码及分页信息。</returns>
    [McpServerTool(Name = "search_model_objects", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("检索模型顶层对象。可按集合缩小范围，按 ID、显示名称或代码匹配。查询列、属性等子对象请先读取所属对象。")]
    public async Task<PageResult<ModelObjectMatch>> SearchAsync(
        [Description("工作区相对模型路径。")] string path,
        [Description("ID、显示名称或代码中的关键词。")] string query = "",
        [Description("inspect_model 返回的集合名，例如 tables 或 conceptualEntities。")] string? collection = null,
        [Description("从零开始的偏移量。")] int offset = 0,
        [Description("每页条数，范围 1–100。")] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        LoadedModel model = await models.LoadAsync(path, cancellationToken);
        string keyword = query.Trim();
        var matches = ModelObjects.Enumerate(model.Document, collection)
            .Where(entry =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return entry.Id.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                    || entry.Name?.Contains(keyword, StringComparison.OrdinalIgnoreCase) == true
                    || entry.Code?.Contains(keyword, StringComparison.OrdinalIgnoreCase) == true;
            })
            .Select(entry => new ModelObjectMatch(entry.Collection, entry.Id, entry.Name, entry.Code))
            .ToArray();
        return ToolPage.Create(matches, offset, limit);
    }

    /// <summary>根据集合和稳定 ID 读取完整对象，含列、属性、键等从属结构。</summary>
    /// <param name="path">工作区相对模型路径。</param>
    /// <param name="collection">搜索结果中的集合名。</param>
    /// <param name="objectId">区分大小写的稳定对象 ID。</param>
    /// <param name="cancellationToken">取消模型加载的请求令牌。</param>
    /// <returns>集合名和完整的对象数据。</returns>
    [McpServerTool(Name = "get_model_object", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("按 search_model_objects 返回的集合名和 ID 读取完整对象，例如表的列、索引和键。")]
    public async Task<ModelObjectDetails> GetAsync(
        [Description("工作区相对模型路径。")] string path,
        [Description("对象集合名。")] string collection,
        [Description("对象稳定 ID，区分大小写。")] string objectId,
        CancellationToken cancellationToken = default)
    {
        LoadedModel model = await models.LoadAsync(path, cancellationToken);
        var entry = ModelObjects.Enumerate(model.Document, collection)
            .FirstOrDefault(candidate => candidate.Id.Equals(objectId, StringComparison.Ordinal));
        if (entry.Value is null)
        {
            throw new McpException("指定集合中未找到该对象。可先使用 search_model_objects 查询对象 ID。");
        }

        return new ModelObjectDetails(entry.Collection, entry.Value);
    }
}
