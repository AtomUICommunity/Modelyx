namespace Modeling.Domain.Versioning;

/// <summary>
/// 表示本地/团队模型仓库（Repository）中的单个签入版本快照，支持历史版本差异对比与一键回滚。
/// </summary>
public sealed class ModelRevisionSnapshot
{
    /// <summary>初始化模型版本快照实例。</summary>
    public ModelRevisionSnapshot()
    {
    }

    /// <summary>获取或设置版本唯一标识。</summary>
    public string RevisionId { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置版本号标签（例如 <c>v1.0</c>、<c>v1.1</c>）。</summary>
    public string VersionLabel { get; set; } = "v1.0";

    /// <summary>获取或设置所属模型仓库分支名称（默认 <c>main</c>）。</summary>
    public string BranchName { get; set; } = "main";

    /// <summary>获取或设置父基线版本标识（用于三方分支合并查找共同祖先）。</summary>
    public string? ParentRevisionId { get; set; }

    /// <summary>获取或设置签入提交者名称。</summary>
    public string Author { get; set; } = "Architect";

    /// <summary>获取或设置签入 UTC 时间戳。</summary>
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>获取或设置版本变更说明。</summary>
    public string CommitMessage { get; set; } = string.Empty;

    /// <summary>获取或设置该版本对应的完整模型 JSON 快照文本。</summary>
    public string SnapshotJson { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前版本快照记录的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public ModelRevisionSnapshot Clone()
    {
        return new ModelRevisionSnapshot
        {
            RevisionId = RevisionId,
            VersionLabel = VersionLabel,
            BranchName = BranchName,
            ParentRevisionId = ParentRevisionId,
            Author = Author,
            CreatedAtUtc = CreatedAtUtc,
            CommitMessage = CommitMessage,
            SnapshotJson = SnapshotJson
        };
    }
}
