namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>描述团队初始化状态和当前浏览器的登录身份，不包含凭据。</summary>
/// <param name="TeamName">团队名称，尚未初始化时为空。</param>
/// <param name="UserName">登录账号，访客时为空。</param>
/// <param name="IsAdmin">账号可管理团队邀请。</param>
/// <param name="TeamId">服务端身份库标识，客户端据此区分同一地址上重建的团队。</param>
public sealed record TeamSession(string? TeamName, string? UserName, bool IsAdmin, Guid TeamId = default);
