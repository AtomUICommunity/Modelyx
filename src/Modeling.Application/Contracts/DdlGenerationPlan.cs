using Modeling.Application.Diagnostics;
using Modeling.Domain.Shared;

namespace Modeling.Application.Contracts;

/// <summary>
/// 表示某一方言针对模型文档生成的确定性有序 DDL 执行计划，包含完整脚本、分段语句及诊断信息。
/// </summary>
public sealed class DdlGenerationPlan
{
    /// <summary>
    /// 初始化 DDL 生成计划实例。
    /// </summary>
    public DdlGenerationPlan()
    {
    }

    /// <summary>
    /// 获取或设置生成该计划所使用的目标数据库方言。
    /// </summary>
    public DatabaseDialectKind Dialect { get; set; } = DatabaseDialectKind.SqlServer;

    /// <summary>
    /// 获取或设置有序分段语句列表（依次为架构、表与候选键、物理索引、延迟外键、注释）。
    /// </summary>
    public List<DdlStatement> Statements { get; set; } = [];

    /// <summary>
    /// 获取或设置按顺序拼装而成的完整可执行 DDL 脚本文本。
    /// </summary>
    public string FullScript { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置模型中是否存在循环外键（已通过表后延迟 ALTER TABLE 约束安全处理）。
    /// </summary>
    public bool HasCyclicForeignKeys { get; set; }

    /// <summary>
    /// 获取或设置 DDL 生成前校验与方言适配期间产生的诊断清单。
    /// </summary>
    public List<ModelDiagnostic> Diagnostics { get; set; } = [];
}
