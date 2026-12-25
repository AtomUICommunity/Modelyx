using Modeling.Workbench.ViewModels;

namespace Modeling.Workbench.Services;

/// <summary>当前用户的本机服务，绑定唯一工作台窗口并通过状态回调报告连接。</summary>
public interface IDesktopMcpServer
{
    /// <summary>开始接收多个本机客户端。回调在 UI 线程报告连接数，监听异常终止时报告空值。</summary>
    void Start(ModelWorkspaceViewModel workspace, bool edit, bool team, Action<int?> connections);

    /// <summary>停止接收新连接并断开活动会话。</summary>
    void Stop();
}
