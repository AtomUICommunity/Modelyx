using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义单个数据库方言的 DDL 生成器边界，保证同一模型在多次生成时产出完全确定性的 SQL 脚本。
/// </summary>
public interface IDdlGenerator
{
    /// <summary>
    /// 获取当前生成器实现的目标数据库方言。
    /// </summary>
    DatabaseDialectKind Dialect { get; }

    /// <summary>
    /// 为指定模型文档生成确定性有序 DDL 执行计划。
    /// </summary>
    /// <param name="document">源物理模型文档。</param>
    /// <returns>包含语句列表、完整脚本与方言诊断的生成计划。</returns>
    DdlGenerationPlan Generate(ModelDocument document);
}
