using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示底部诊断抽屉中单条模型校验或导入兼容性诊断的可绑定视图项。
/// </summary>
public sealed class DiagnosticItemViewModel
{
    /// <summary>
    /// 初始化诊断展示视图项。
    /// </summary>
    public DiagnosticItemViewModel()
    {
    }

    /// <summary>
    /// 获取或设置诊断规则编码。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置严重级别。
    /// </summary>
    public DiagnosticSeverity Severity { get; set; }

    /// <summary>
    /// 获取或设置严重级别的中文徽章文字。
    /// </summary>
    public string SeverityLabel { get; set; } = "提示";

    /// <summary>
    /// 获取或设置 Ant Design 标签配色名（error / warning / processing）。
    /// </summary>
    public string TagColor { get; set; } = "blue";

    /// <summary>
    /// 获取或设置诊断正文消息。
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置定位信息（对象名或 XML 行列号）。
    /// </summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置修复建议文本。
    /// </summary>
    public string Suggestion { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置可跳转定位的目标模型对象标识。
    /// </summary>
    public string? TargetObjectId { get; set; }

    /// <summary>当前规则有明确对象且具备自动更正时，结果工具栏允许执行更正。</summary>
    public bool SupportsAutoCorrection => TargetObjectId is not null && ModelCheckCorrection.Supports(Code);

    /// <summary>用实际显示级别投影错误信息，保持源诊断不变以便模型检查、导入和生成分别使用。</summary>
    public static DiagnosticItemViewModel From(ModelDiagnostic item, DiagnosticSeverity severity) => new()
    {
        Code = item.Code,
        Severity = severity,
        SeverityLabel = severity switch { DiagnosticSeverity.Error => "错误", DiagnosticSeverity.Warning => "警告", _ => "提示" },
        TagColor = severity switch { DiagnosticSeverity.Error => "error", DiagnosticSeverity.Warning => "warning", _ => "processing" },
        Message = item.Message,
        Location = item.Location ?? "全局模型",
        Suggestion = item.Suggestion ?? string.Empty,
        TargetObjectId = item.TargetObjectId
    };
}
