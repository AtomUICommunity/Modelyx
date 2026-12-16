namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>对应团队模型历史中一条可展示的元数据，不传输历史文档正文。</summary>
/// <param name="Version">仓库版本标签。</param>
/// <param name="Author">由服务端确认的提交账号。</param>
/// <param name="Message">成员填写的变更说明。</param>
/// <param name="CreatedAtUtc">提交发生的 UTC 时间。</param>
public sealed record SharedModelRevision(string Version, string Author, string Message, DateTimeOffset CreatedAtUtc)
{
    /// <summary>以客户端本地时间显示版本提交时刻。</summary>
    public string LocalTime => CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
}
