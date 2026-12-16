namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>自助创建只接收名称，加入只接收邀请码，身份均来自账号会话。</summary>
public sealed record CloudTeamRequest(string? Name = null, string? Code = null);
