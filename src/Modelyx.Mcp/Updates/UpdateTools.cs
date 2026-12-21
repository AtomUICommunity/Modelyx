using System.ComponentModel;
using ModelContextProtocol.Server;
using Modeling.Updates;

namespace Modelyx.Mcp.Updates;

/// <summary>按实际 MCP 进程版本与运行平台选择软件包，不访问模型目录。</summary>
internal sealed class UpdateTools(ReleaseClient client, WorkbenchRuntime runtime)
{
    /// <summary>检查稳定发行，返回经过来源校验的包链接、字节数及 SHA-256。失败与暂无版本分开表示。</summary>
    [McpServerTool(Name = "check_mcp_update", ReadOnly = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("联网检查 Modelyx MCP 更新。内置服务随桌面程序一起更新，返回桌面安装包信息。独立服务查询 MCP 发行包。不会安装或修改模型。")]
    public async Task<UpdateResult> CheckAsync(CancellationToken cancellationToken)
    {
        ReleaseInfo? release = null;
        string? error = null;
        try { release = await client.CheckAsync(cancellationToken); }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested) { error = ReleaseClient.Describe(ex); }
        var available = release is not null && client.IsNewer(release.Version);
        return new(client.Current, release?.Version.ToString(), available, release?.Page ?? client.ReleasesPage,
            available ? release?.Package : null, client.Subscribed, client.InvalidServer, error, runtime.Desktop);
    }
}
