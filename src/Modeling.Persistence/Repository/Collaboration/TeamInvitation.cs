namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>管理员生成的、仅在签发响应中返回的邀请码。</summary>
/// <param name="Code">领取账号时使用的一次性凭据。</param>
/// <param name="ExpiresAtUtc">凭据的 UTC 截止时间。</param>
public sealed record TeamInvitation(string Code, DateTimeOffset ExpiresAtUtc);
