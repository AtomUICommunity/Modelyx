#:project ../src/Modelyx.Mcp/Modelyx.Mcp.csproj
// .NET 10: dotnet run --file tests/IssueMcpUpdates.cs
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Modeling.Updates;
using Modeling.Workbench.ViewModels;
using Modelyx.Mcp;

// 只构建宿主，不启动管道或联网。通过实际注册的更新客户端解析混合发行列表。
Environment.SetEnvironmentVariable("MODELYX_UPDATE_SERVER", "https://updates.example.org");
var assembly = typeof(DesktopMcpServer).Assembly;
var runtimeType = Type.GetType("Modelyx.Mcp.WorkbenchRuntime, Modelyx.Mcp", true)!;
var build = Type.GetType("Modelyx.Mcp.McpHost, Modelyx.Mcp", true)!.GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)!;
var select = typeof(ReleaseClient).GetMethod("SelectRelease", BindingFlags.Instance | BindingFlags.NonPublic)!;
using var releases = JsonDocument.Parse("""
    [
      {"draft":false,"prerelease":false,"tag_name":"mcp-v9.0.0","assets":[]},
      {"draft":false,"prerelease":false,"tag_name":"v2.0.0","assets":[]}
    ]
    """);
foreach (bool desktop in new[] { true, false })
{
    var workspace = desktop ? new ModelWorkspaceViewModel() : null;
    var runtime = Activator.CreateInstance(runtimeType, workspace, false, false, CancellationToken.None);
    // 两种模式都注入空流，解析后台服务时不读取运行测试的终端。
    using var host = (IHost)build.Invoke(null, [AppContext.BaseDirectory, runtime, Stream.Null])!;
    var client = host.Services.GetRequiredService<ReleaseClient>();
    var release = (ReleaseInfo)select.Invoke(client, [releases.RootElement, null])!;
    bool listener = host.Services.GetServices<IHostedService>().Any(s => s.GetType().Name == "UpdateListener");
    if (release.Version.ToString() != (desktop ? "2.0.0" : "9.0.0") || !client.Subscribed || listener == desktop
        || client.Current != assembly.GetName().Version!.ToString(3))
        throw new InvalidOperationException($"更新通道或通知注册异常，桌面模式={desktop}，发行版本={release.Version}。");
    Console.WriteLine($"{(desktop ? "桌面内置" : "独立进程")} MCP {client.Current}，目标 {release.Version}，独立监听={listener}");
}
