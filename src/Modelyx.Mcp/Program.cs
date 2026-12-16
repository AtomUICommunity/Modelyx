using Microsoft.Extensions.Hosting;
using Modelyx.Mcp;

string? root = Environment.GetEnvironmentVariable("MODELYX_MCP_ROOT");
if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) || !Directory.Exists(root))
{
    Console.Error.WriteLine("请将 MODELYX_MCP_ROOT 设置为已有模型目录的绝对路径。");
    return 2;
}

await McpHost.Build(root, new WorkbenchRuntime(null, true, false)).RunAsync();
return 0;
