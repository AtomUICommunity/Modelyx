namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>从团队仓库获取的完整模型与后续提交的基线。</summary>
/// <param name="Model">当前模型的仓库摘要。</param>
/// <param name="DocumentJson">最新模型文档 JSON。</param>
public sealed record SharedModelSnapshot(SharedModelSummary Model, string DocumentJson);
