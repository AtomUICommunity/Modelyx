namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>由同源浏览器提交的团队登录表单。</summary>
/// <param name="UserName">团队账号。</param>
/// <param name="Password">账号的密码。</param>
public sealed record TeamLogin(string? UserName, string? Password);
