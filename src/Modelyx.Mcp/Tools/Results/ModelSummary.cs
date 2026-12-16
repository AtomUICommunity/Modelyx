using Modeling.Application.Diagnostics;
using Modeling.Domain.Shared;

namespace Modelyx.Mcp.Tools.Results;

/// <summary>模型文件的身份、架构版本、数据库配置及对象规模。</summary>
/// <param name="Path">原模型的工作区相对路径。</param>
/// <param name="Id">模型稳定标识。</param>
/// <param name="DisplayName">模型在工作台中的显示名称。</param>
/// <param name="Kind">主模型类别。</param>
/// <param name="SchemaVersion">加载后的模型架构版本。</param>
/// <param name="TargetDialect">模型配置的数据库方言。</param>
/// <param name="TargetDialectVersion">模型配置的数据库方言版本。</param>
/// <param name="DefaultDiagramId">模型指定的默认图纸 ID，未指定时为空。</param>
/// <param name="Collections">以模型 JSON 字段名为键的顶层对象数量。</param>
/// <param name="IsFutureVersion">是否仅加载了未来架构模型中可识别的字段。</param>
/// <param name="Diagnostics">文件读取、迁移和引用核验诊断。</param>
internal sealed record ModelSummary(string Path, string Id, string DisplayName, ModelKind Kind, int SchemaVersion,
    DatabaseDialectKind TargetDialect, string TargetDialectVersion, string? DefaultDiagramId,
    IReadOnlyDictionary<string, int> Collections, bool IsFutureVersion, IReadOnlyList<ModelDiagnostic> Diagnostics);
