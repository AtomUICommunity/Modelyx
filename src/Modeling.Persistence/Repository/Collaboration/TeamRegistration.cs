namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>首次初始化或使用邀请码加入团队所需的表单。</summary>
/// <param name="UserName">团队内唯一账号，不区分大小写。</param>
/// <param name="Password">用户自己设置的密码。</param>
/// <param name="Code">初始化凭据或一次性邀请码。</param>
/// <param name="TeamName">初始化时设置的团队名称。</param>
public sealed record TeamRegistration(string? UserName, string? Password, string? Code, string? TeamName = null);
