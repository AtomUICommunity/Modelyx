using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Modeling.Updates;

namespace Modelyx.Mcp.Updates;

/// <summary>桌面内置服务跟随工作台发行，独立进程使用自己的发行和通知。</summary>
internal static class UpdateRegistration
{
    /// <summary>桌面宿主已有更新订阅，避免每个 MCP 连接重复推送或提前标记桌面更新已读。</summary>
    internal static IMcpServerBuilder WithModelyxUpdates(this IMcpServerBuilder builder, JsonSerializerOptions options, bool desktop)
    {
        var settings = Environment.GetEnvironmentVariable("MODELYX_SETTINGS_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Modelyx");
        var channel = desktop ? ReleaseChannel.Desktop : ReleaseChannel.Mcp;
        var client = new ReleaseClient(channel, settings, typeof(UpdateRegistration).Assembly);
        builder.Services.AddSingleton(client);
        if (!desktop && client.Subscribed)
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
