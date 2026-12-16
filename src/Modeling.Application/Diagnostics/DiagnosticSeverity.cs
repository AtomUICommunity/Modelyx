namespace Modeling.Application.Diagnostics;

/// <summary>
/// 表示模型校验、导入或 DDL 生成过程中产出的诊断严重级别。
/// </summary>
public enum DiagnosticSeverity
{
    /// <summary>
    /// 提示性信息，不影响模型保存或 SQL 生成。
    /// </summary>
    Info = 0,

    /// <summary>
    /// 警告信息，可能存在兼容性损失或潜在设计风险，但仍可继续执行。
    /// </summary>
    Warning = 1,

    /// <summary>
    /// 错误信息，违反核心完整性规则或目标方言约束，应先修复再执行部署。
    /// </summary>
    Error = 2
}
