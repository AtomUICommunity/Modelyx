using System.ComponentModel;
using Modeling.Application.Analysis;
using Modeling.Application.Diagnostics;
using Modeling.Application.Diff;
using Modeling.Application.Validation;
using Modeling.Domain.Shared;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Modelyx.Mcp.Models;
using Modelyx.Mcp.Tools.Results;

namespace Modelyx.Mcp.Tools;

/// <summary>通过现有应用服务提供完整性校验、版本比较和血缘影响分析。</summary>
internal sealed class ModelAnalysisTools(ModelFiles models, IModelValidator validator)
{
    /// <summary>按工作台模型规则验证文档，包含加载阶段的格式和引用诊断。</summary>
    /// <param name="path">工作区相对模型路径。</param>
    /// <param name="offset">诊断分页的起始偏移量。</param>
    /// <param name="limit">最大返回诊断数量。</param>
    /// <param name="cancellationToken">取消加载或校验前检查的请求令牌。</param>
    /// <returns>校验状态及按严重程度排序的分页诊断。</returns>
    [McpServerTool(Name = "validate_model", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("按工作台规则校验模型。返回全量错误状态及分页诊断，包含读取阶段的兼容性和引用问题。")]
    public async Task<ModelValidation> ValidateAsync(
        [Description("工作区相对模型路径。")] string path,
        [Description("从零开始的偏移量。")] int offset = 0,
        [Description("每页条数，范围 1–100。")] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        LoadedModel model = await models.LoadAsync(path, cancellationToken);
        var diagnostics = model.Diagnostics.Concat(validator.Validate(model.Document))
            .OrderByDescending(item => item.Severity).ToArray();
        return new ModelValidation(diagnostics.All(item => item.Severity != DiagnosticSeverity.Error),
            ToolPage.Create(diagnostics, offset, limit));
    }

    /// <summary>比较物理模型版本，以基线为当前状态、目标为预期状态计算表与外键差异。</summary>
    /// <param name="baselinePath">基线模型的工作区相对路径。</param>
    /// <param name="targetPath">目标模型的工作区相对路径。</param>
    /// <param name="strategy">稳定 ID 或限定名匹配策略。</param>
    /// <param name="offset">差异分页的起始偏移量。</param>
    /// <param name="limit">最大返回差异数量。</param>
    /// <param name="cancellationToken">取消加载的请求令牌。</param>
    /// <returns>差异的全量计数和分页属性变更。</returns>
    [McpServerTool(Name = "compare_models", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("对比基线和目标 PDM 的表与外键。返回新增、删除、修改、待确认条目及属性差异。")]
    public async Task<ModelComparison> CompareAsync(
        [Description("基线模型相对路径。")] string baselinePath,
        [Description("目标模型相对路径。")] string targetPath,
        [Description("同一模型的版本默认用 ByStableId。独立来源的物理模型可用 ByQualifiedName。")] DiffMatchStrategy strategy = DiffMatchStrategy.ByStableId,
        [Description("从零开始的偏移量。")] int offset = 0,
        [Description("每页条数，范围 1–100。")] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var baseline = await models.LoadAsync(baselinePath, cancellationToken);
        var target = await models.LoadAsync(targetPath, cancellationToken);
        // 现有比较器只处理物理表和外键，保护其他模型免于被误判为无差异。
        if (baseline.Document.Kind != ModelKind.Physical || target.Document.Kind != ModelKind.Physical)
        {
            throw new McpException("此工具比较物理数据模型（PDM）的表和外键。");
        }

        ModelDiffResult result = new ModelDiffService().CompareDocuments(baseline.Document, target.Document, strategy, targetPath);
        var items = result.Items.Select(item => new ModelChange(item.ChangeKind, item.ObjectKind, item.Title,
            item.Summary, item.AmbiguityHint, item.ExistingObjectId, item.PropertyChanges)).ToArray();
        return new ModelComparison(result.Strategy, result.AddedCount, result.RemovedCount, result.ModifiedCount,
            result.PendingCount, ToolPage.Create(items, offset, limit));
    }

    /// <summary>追踪对象在当前文档内的跨层血缘、关系及关联影响。</summary>
    /// <param name="path">工作区相对模型路径。</param>
    /// <param name="objectId">起点对象的稳定 ID，允许从对象详情取子对象 ID。</param>
    /// <param name="offset">影响结果分页的起始偏移量。</param>
    /// <param name="limit">最大返回结果数量。</param>
    /// <param name="cancellationToken">取消模型加载的请求令牌。</param>
    /// <returns>上下游方向、模型层、目标 ID 及关联说明。</returns>
    [McpServerTool(Name = "analyze_model_impact", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("从模型对象 ID 出发分析当前文档内的上下游血缘和关联影响。")]
    public async Task<PageResult<ImpactAnalysisItem>> AnalyzeImpactAsync(
        [Description("工作区相对模型路径。")] string path,
        [Description("分析起点的稳定 ID。")] string objectId,
        [Description("从零开始的偏移量。")] int offset = 0,
        [Description("每页条数，范围 1–100。")] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var model = await models.LoadAsync(path, cancellationToken);
        return ToolPage.Create(new ImpactAnalysisService().Analyze(model.Document, objectId), offset, limit);
    }
}
