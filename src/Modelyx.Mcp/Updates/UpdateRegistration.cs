using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Modeling.Updates;

namespace Modelyx.Mcp.Updates;

/// <summary>独立注册 MCP 自身的发行查询与可选通知，避免依赖桌面窗口的运行状态。</summary>
internal static class UpdateRegistration
{
    /// <summary>安装只读工具。配置了更新服务时才在完成协议握手后启动推送监听。</summary>
    internal static IMcpServerBuilder WithModelyxUpdates(this IMcpServerBuilder builder, JsonSerializerOptions options)
    {
        var settings = Environment.GetEnvironmentVariable("MODELYX_SETTINGS_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Modelyx");
        var client = new ReleaseClient(ReleaseChannel.Mcp, settings, typeof(UpdateRegistration).Assembly);
        builder.Services.AddSingleton(client);
        if (client.Subscribed)
        {
            var initialized = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            builder.Services.AddSingleton(initialized);
            builder.Services.Configure<McpServerOptions>(server =>
            {
                server.Capabilities ??= new();
                // 现有 stdio 客户端以 2025-11-25 初始化并通过标准日志通知展示更新。
#pragma warning disable MCP9005
                server.Capabilities.Logging = new();
#pragma warning restore MCP9005
                server.Handlers.NotificationHandlers = [
                    .. server.Handlers.NotificationHandlers ?? [],
                    new(NotificationMethods.InitializedNotification, (_, _) =>
                    {
                        initialized.TrySetResult();
                        return ValueTask.CompletedTask;
                    })
                ];
            });
            builder.Services.AddHostedService<UpdateListener>();
        }
        return builder.WithTools<UpdateTools>(options);
    }
}
