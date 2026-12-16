namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>供团队成员查看的成员目录项。</summary>
/// <param name="UserName">账号名称。</param>
/// <param name="IsAdmin">账号是否为管理员。</param>
/// <param name="Id">服务端分配的稳定标识，用于管理员移除指定成员。</param>
public sealed record TeamMember(string UserName, bool IsAdmin, string Id);
