using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Modeling.Persistence.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using Modeling.Application.Validation;
using Modelyx.Mcp.Models;
using Modelyx.Mcp.Tools;
using Modelyx.Mcp.Updates;
using Modelyx.Mcp.Workspace;

namespace Modelyx.Mcp;

/// <summary>独立进程与桌面管道共享一份工具注册表，仅在授权编辑后注册写入工具。</summary>
internal static class McpHost
{
    internal static IHost Build(string root, WorkbenchRuntime runtime, Stream? channel = null)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            DisableDefaults = true, Args = [], ContentRootPath = AppContext.BaseDirectory
        });
        // stdout 专用于 MCP 帧，启动信息和运行日志发到 stderr。
        if (channel is null) builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.AddSingleton(new WorkspaceFiles(root));
        builder.Services.AddSingleton<ModelFiles>();
        builder.Services.AddSingleton<IModelValidator, ModelValidator>();

        // 工具的 object 结果还可能包含模型实体，共用工程文件的编译期契约。
        var jsonOptions = new JsonSerializerOptions(McpJsonContext.Default.Options)
        {
            TypeInfoResolver = JsonTypeInfoResolver.Combine(McpJsonContext.Default, ModelJsonContext.Default)
        };

        builder.Services.AddSingleton(runtime);
        var server = builder.Services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation
                {
                    Name = "modelyx",
                    Title = "Modelyx",
                    Version = Assembly.GetExecutingAssembly().GetName().Version!.ToString(3)
                };
                options.ServerInstructions =
                    "Modelyx 建模工具。路径相对于已配置的模型目录。先用 list_models 查找文件，再读取模型或选择操作。使用 workbench_status 查看工作台，workbench_inspect 发现可用动作与属性。";
            });
        if (channel is null) server.WithStdioServerTransport();
        else server.WithStreamServerTransport(channel, channel);
        server.WithModelyxUpdates(jsonOptions, runtime.Desktop)
            .WithTools<ModelQueryTools>(jsonOptions)
            .WithTools<ModelAnalysisTools>(jsonOptions)
            .WithTools<GenerationTools>(jsonOptions)
            .WithTools<WorkbenchQueryTools>(jsonOptions);
        if (runtime.Edit)
            server.WithTools<ModelAuthoringTools>(jsonOptions).WithTools<WorkbenchActionTools>(jsonOptions);
        return builder.Build();

    }
}
