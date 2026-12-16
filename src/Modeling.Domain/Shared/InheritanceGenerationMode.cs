namespace Modeling.Domain.Shared;

/// <summary>
/// 表示 概念/逻辑继承关系正向转换为物理数据模型（PDM）时的表生成策略。
/// </summary>
public enum InheritanceGenerationMode
{
    /// <summary>父子分表（Table per Class）：同时生成父表与各子表，子表自动继承父表主键并建立 1:1 标识外键。</summary>
    GenerateParentAndChildren = 0,

    /// <summary>仅生成子表（Generate Children Only）：不生成父表，将父实体全部属性与主键下推至每个子表。</summary>
    GenerateChildrenOnly = 1,

    /// <summary>仅生成父表（Single Table / Generate Parent Only）：合并全部子实体属性到父表，并自动追加类型区分列 <c>DISCRIMINATOR</c>。</summary>
    GenerateParentOnly = 2
}
