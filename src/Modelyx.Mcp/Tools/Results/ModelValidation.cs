using Modeling.Application.Diagnostics;

namespace Modelyx.Mcp.Tools.Results;

/// <summary>模型校验状态和当前页诊断。</summary>
/// <param name="IsValid">整份模型在加载和校验阶段均无错误时为真。</param>
/// <param name="Diagnostics">包含信息、警告和错误的分页诊断。</param>
internal sealed record ModelValidation(bool IsValid, PageResult<ModelDiagnostic> Diagnostics);
