namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>部署方公开的团队入口，成员及文件清单仅在登录后可见。</summary>
/// <param name="Key">云团队路由键；空字符串表示自部署默认团队。</param>
/// <param name="Name">选择工作区时显示的名称。</param>
public sealed record TeamWorkspaceEntry(string Key, string Name);
