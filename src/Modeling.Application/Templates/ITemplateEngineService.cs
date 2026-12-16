using Modeling.Domain.Documents;

namespace Modeling.Application.Templates;

/// <summary>
/// 定义 GTL（Generation Template Language）风格自定义代码与文档模板求值引擎契约。
/// </summary>
public interface ITemplateEngineService
{
    /// <summary>
    /// 基于活动模型文档求值给定的 GTL 风格模板脚本，支持 <c>%ModelName%</c>、<c>%Dialect%</c>、
    /// <c>.foreach_item(Tables) ... .next()</c>、<c>.foreach_item(Columns) ... .next()</c> 与对象占位符展开。
    /// </summary>
    /// <param name="document">当前模型文档。</param>
    /// <param name="templateBody">GTL 风格模板正文。</param>
    /// <returns>求值展开后的最终文本。</returns>
    string Evaluate(ModelDocument document, string templateBody);
}
