using Modeling.Domain.Documents;

namespace Modeling.Application.CodeGen;

/// <summary>
/// 定义面向对象模型（OOM）多语言源码生成器契约。
/// </summary>
public interface IOomCodeGenerator
{
    /// <summary>
    /// 根据文档中的 UML 分类器与继承/实现关系生成指定目标语言的源代码文本。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <param name="language">目标编程语言。</param>
    /// <returns>格式化后的完整源代码文本。</returns>
    string Generate(ModelDocument document, TargetCodeLanguage language);
}
