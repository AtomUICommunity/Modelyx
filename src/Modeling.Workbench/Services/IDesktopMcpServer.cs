using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Services;

/// <summary>当前用户的本机服务，绑定唯一工作台窗口并通过状态回调报告连接。</summary>
public interface IDesktopMcpServer
{
    /// <summary>开始接收 MCP 客户端连接，失败时不占用端点。</summary>
    void Start(ModelWorkspaceViewModel workspace, string root, bool edit, bool team, Action<string> status);

    /// <summary>停止接收新连接并断开活动会话。</summary>
    void Stop();
}
