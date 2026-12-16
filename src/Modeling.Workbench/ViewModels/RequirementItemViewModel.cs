namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示需求管理矩阵（RQM）中的单条需求展示与编辑行视图模型。
/// </summary>
public sealed class RequirementItemViewModel
{
    /// <summary>
    /// 初始化需求条目视图模型。
    /// </summary>
    /// <param name="id">需求稳定标识。</param>
    /// <param name="code">需求编号。</param>
    /// <param name="title">需求标题。</param>
    /// <param name="description">需求说明。</param>
    /// <param name="priority">优先级。</param>
    /// <param name="status">当前状态。</param>
    /// <param name="owner">负责人。</param>
    /// <param name="linkedObjectId">关联模型对象稳定标识。</param>
    /// <param name="linkedObjectDisplay">关联模型对象的友好显示名称。</param>
    public RequirementItemViewModel(
        string id,
        string code,
        string title,
        string description,
        string priority,
        string status,
        string owner,
        string? linkedObjectId,
        string linkedObjectDisplay)
    {
        Id = id;
        Code = code;
        Title = title;
        Description = description;
        Priority = priority;
        Status = status;
        Owner = owner;
        LinkedObjectId = linkedObjectId;
        LinkedObjectDisplay = linkedObjectDisplay;
    }

    /// <summary>获取需求唯一标识。</summary>
    public string Id { get; }

    /// <summary>获取需求编号。</summary>
    public string Code { get; }

    /// <summary>获取需求标题。</summary>
    public string Title { get; }

    /// <summary>获取需求验收说明。</summary>
    public string Description { get; }

    /// <summary>获取需求优先级。</summary>
    public string Priority { get; }

    /// <summary>获取需求生命周期状态。</summary>
    public string Status { get; }

    /// <summary>获取负责人名称。</summary>
    public string Owner { get; }

    /// <summary>获取关联模型对象标识。</summary>
    public string? LinkedObjectId { get; }

    /// <summary>获取关联模型对象可读摘要。</summary>
    public string LinkedObjectDisplay { get; }
}
