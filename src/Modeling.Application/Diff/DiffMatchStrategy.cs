namespace Modeling.Application.Diff;

/// <summary>
/// 表示模型版本比较时所采用的对象匹配策略。
/// </summary>
public enum DiffMatchStrategy
{
    /// <summary>
    /// 文件版本比较策略：优先按对象全局稳定标识（ID）精确匹配。
    /// </summary>
    ByStableId = 0,

    /// <summary>
    /// 数据库快照比较策略：按方言架构限定名（Schema.Code）匹配，并对疑似改名给出待确认提示。
    /// </summary>
    ByQualifiedName = 1
}
