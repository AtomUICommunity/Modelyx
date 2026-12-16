namespace Modeling.Application.CodeGen;

/// <summary>
/// 表示面向对象模型（OOM）支持生成的目标编程语言。
/// </summary>
public enum TargetCodeLanguage
{
    /// <summary>
    /// C# (.NET 10) 源码。
    /// </summary>
    CSharp = 0,

    /// <summary>
    /// Java 21 源码。
    /// </summary>
    Java = 1,

    /// <summary>
    /// TypeScript 5 源码。
    /// </summary>
    TypeScript = 2
}
