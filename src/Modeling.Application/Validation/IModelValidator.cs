using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;

namespace Modeling.Application.Validation;

/// <summary>
/// 定义模型完整性与方言合规性校验契约。
/// </summary>
public interface IModelValidator
{
    /// <summary>
    /// 对给定模型文档执行全面规则检查，返回结构化诊断集合。
    /// </summary>
    /// <param name="document">待校验的模型文档。</param>
    /// <returns>按严重级别与对象顺序排列的诊断集合。</returns>
    IReadOnlyList<ModelDiagnostic> Validate(ModelDocument document);
}
