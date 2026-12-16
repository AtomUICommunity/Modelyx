using System.ComponentModel;
using ModelContextProtocol.Server;
using Modeling.Updates;

namespace Modelyx.Mcp.Updates;

/// <summary>按实际 MCP 进程版本与运行平台选择软件包，不访问模型目录。</summary>
internal sealed class UpdateTools(ReleaseClient client)
{
    /// <summary>检查稳定发行，返回经过来源校验的包链接、字节数及 SHA-256。失败与暂无版本分开表示。</summary>
    [McpServerTool(Name = "check_mcp_update", ReadOnly = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("联网查询 Modelyx MCP 服务本身的稳定版与当前平台下载地址和 SHA-256。不会安装或修改模型。")]
    public async Task<UpdateResult> CheckAsync(CancellationToken cancellationToken)
    {
        ReleaseInfo? release = null;
        string? error = null;
        try { release = await client.CheckAsync(cancellationToken); }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested) { error = ReleaseClient.Describe(ex); }
        var available = release is not null && client.IsNewer(release.Version);
        return new(client.Current, release?.Version.ToString(), available, release?.Page ?? client.ReleasesPage,
            available ? release?.Package : null, client.Subscribed, client.InvalidServer, error);
    }
}
