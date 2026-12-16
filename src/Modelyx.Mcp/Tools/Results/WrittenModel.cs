using Modeling.Application.Diagnostics;
using Modeling.Domain.Shared;

namespace Modelyx.Mcp.Tools.Results;

/// <summary>已成功发布的新模型文件及来源诊断。</summary>
/// <param name="Path">新文件的工作区相对路径。</param>
/// <param name="Id">模型文档的稳定标识。</param>
/// <param name="DisplayName">模型在工作台中的显示名称。</param>
/// <param name="Kind">新文件的主模型类别。</param>
/// <param name="Collections">各顶层模型对象集合的条目数量。</param>
/// <param name="Diagnostics">解析、转换或逆向读取阶段保留的诊断。</param>
internal sealed record WrittenModel(string Path, string Id, string DisplayName, ModelKind Kind,
    IReadOnlyDictionary<string, int> Collections, IReadOnlyList<ModelDiagnostic> Diagnostics);
