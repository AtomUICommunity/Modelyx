using System.Text.Json;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Modeling.Updates;

namespace Modelyx.Mcp.Updates;

/// <summary>只发送标准 MCP 通知，不向 stdout 写普通文本，不打开桌面窗口。</summary>
internal sealed class UpdateListener(McpServer server, ReleaseClient client, TaskCompletionSource initialized) : BackgroundService
{
    /// <summary>等待客户端确认初始化，按客户端日志等级过滤提醒，宿主退出时取消网络请求。</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await initialized.Task.WaitAsync(stoppingToken);
        await client.WatchAsync(async release =>
        {
            // 仅面向已完成初始化握手的客户端，保留对现有日志协议的兼容。
#pragma warning disable MCP9005
            if (server.LoggingLevel is > LoggingLevel.Notice) return;
            await server.SendNotificationAsync(NotificationMethods.LoggingMessageNotification,
                new LoggingMessageNotificationParams
                {
                    Level = LoggingLevel.Notice,
                    Logger = "modelyx.updates",
                    Data = JsonSerializer.SerializeToElement(new System.Text.Json.Nodes.JsonObject
                    {
                        ["message"] = $"Modelyx MCP {release.Version} 已发布，可调用 check_mcp_update 查看下载信息。",
                        ["releaseUrl"] = release.Page.ToString()
                    }, McpJsonContext.Default.JsonObject)
                }, cancellationToken: stoppingToken);
#pragma warning restore MCP9005
        }, stoppingToken);
    }
}
