namespace Modeling.Application.Diff;

/// <summary>
/// 表示模型差异比较中单个条目的变更状态分类。
/// </summary>
public enum DiffChangeKind
{
    /// <summary>
    /// 来源模型存在而当前文档不存在的新增对象。
    /// </summary>
    Added = 0,

    /// <summary>
    /// 两端均存在但列定义、键、索引或外键属性发生变化的修改对象。
    /// </summary>
    Modified = 1,

    /// <summary>
    /// 当前文档存在而来源模型中已不存在的待删除对象。
    /// </summary>
    Removed = 2,

    /// <summary>
    /// 疑似发生重命名或存在匹配歧义，需要用户明确确认的待确认条目。
    /// </summary>
    PendingConfirmation = 3
}
