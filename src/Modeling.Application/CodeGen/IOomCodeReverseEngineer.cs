using Modeling.Domain.Documents;

namespace Modeling.Application.CodeGen;

/// <summary>
/// 定义面向对象源代码（C# / Java / TypeScript）逆向工程服务契约，将源码解析为 OOM 类、接口、枚举、属性、操作、继承/实现关系与类图。
/// </summary>
public interface IOomCodeReverseEngineer
{
    /// <summary>
    /// 从给定语言的源代码文本中逆向解析生成完整的 OOM 模型文档及自动布局的 UML 类图。
    /// </summary>
    /// <param name="sourceCode">C#、Java 或 TypeScript 源代码文本。</param>
    /// <param name="language">源代码目标语言。</param>
    /// <param name="modelName">生成模型的显示名称。</param>
    /// <returns>包含全部解析分类器、关系和 UML 类图符号的新模型文档。</returns>
    ModelDocument ReverseEngineer(string sourceCode, TargetCodeLanguage language, string modelName = "逆向面向对象模型");
}
