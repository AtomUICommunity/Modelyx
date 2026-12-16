namespace Modeling.Application.Diagnostics;

/// <summary>
/// 表示单条结构化模型诊断信息，支持定位到领域对象标识及导入源文件行列位置。
/// </summary>
public sealed class ModelDiagnostic
{
    /// <summary>
    /// 初始化模型诊断记录。
    /// </summary>
    public ModelDiagnostic()
    {
    }

    /// <summary>
    /// 使用核心诊断字段初始化诊断记录。
    /// </summary>
    /// <param name="code">稳定的机器可读诊断编码（如 <c>MDL001</c>、<c>PDM102</c>）。</param>
    /// <param name="severity">诊断严重级别。</param>
    /// <param name="message">面向用户的中文诊断描述。</param>
    /// <param name="targetObjectId">可选的关联模型对象稳定标识，用于界面点击跳转高亮。</param>
    /// <param name="location">可选的定位摘要（例如表名、列名或 XML 行列号）。</param>
    /// <param name="suggestion">可选的修复建议说明。</param>
    public ModelDiagnostic(
        string code,
        DiagnosticSeverity severity,
        string message,
        string? targetObjectId = null,
        string? location = null,
        string? suggestion = null)
    {
        Code = code;
        Severity = severity;
        Message = message;
        TargetObjectId = targetObjectId;
        Location = location;
        Suggestion = suggestion;
    }

    /// <summary>
    /// 获取或设置稳定的诊断规则编码。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置诊断严重级别。
    /// </summary>
    public DiagnosticSeverity Severity { get; set; } = DiagnosticSeverity.Info;

    /// <summary>
    /// 获取或设置详细的诊断说明文本。
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置受影响领域对象的稳定标识，无对应对象时为 <c>null</c>。
    /// </summary>
    public string? TargetObjectId { get; set; }

    /// <summary>
    /// 获取或设置对象或源文件的位置定位文本。
    /// </summary>
    public string? Location { get; set; }

    /// <summary>
    /// 获取或设置针对该问题的可操作修复建议。
    /// </summary>
    public string? Suggestion { get; set; }
}
