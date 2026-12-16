namespace Modeling.Domain.Shared;

/// <summary>
/// 表示逻辑数据模型关系端点的基数约束。
/// </summary>
public enum CardinalityKind
{
    /// <summary>
    /// 零或一（0..1）。
    /// </summary>
    ZeroOrOne = 0,

    /// <summary>
    /// 恰好为一（1..1）。
    /// </summary>
    ExactlyOne = 1,

    /// <summary>
    /// 零或多（0..*）。
    /// </summary>
    ZeroOrMany = 2,

    /// <summary>
    /// 一或多（1..*）。
    /// </summary>
    OneOrMany = 3
}
