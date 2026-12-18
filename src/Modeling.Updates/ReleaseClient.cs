using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Modeling.Updates;

/// <summary>只向指定的公开仓库查询发行。推送服务不能提供下载链接、仓库或摘要。</summary>
public sealed partial class ReleaseClient
{
    private const string Repository = "AtomUICommunity/Modelyx";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
        MaxResponseContentBufferSize = 8 * 1024 * 1024,
        DefaultRequestHeaders = { UserAgent = { new("Modelyx", "1.0") } }
    };

    private readonly ReleaseChannel _channel;
    private readonly Uri _api = new("https://api.github.com/");
    private readonly Uri _web = new("https://github.com/");
    private readonly Uri? _events;
    private readonly string _marker;

    /// <summary>从产品程序集取版本，按产品隔离已提示记录。共享进程中的 MCP 必须提供自己的程序集。</summary>
    /// <param name="channel">桌面或独立 MCP 的稳定更新通道。</param>
    /// <param name="settings">本机个人设置目录。</param>
    /// <param name="product">当前产品程序集，缺省使用进程入口程序集。</param>
    public ReleaseClient(ReleaseChannel channel, string settings, Assembly? product = null)
    {
        _channel = channel;
        IsInstalled = channel == ReleaseChannel.Desktop && OperatingSystem.IsWindows()
            && string.Equals(Environment.ProcessPath, Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "Programs", "Modelyx", "Modelyx.exe"),
                StringComparison.OrdinalIgnoreCase);
        _marker = Path.Combine(settings, $"update-{channel}.txt");
        var assembly = product ?? Assembly.GetEntryAssembly()!;
        Current = assembly.GetName().Version!.ToString(3);
        IsPreview = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion.Split('+')[0].Contains('-') == true;
        var server = Environment.GetEnvironmentVariable("MODELYX_UPDATE_SERVER")
            ?? typeof(ReleaseClient).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "ModelyxUpdateServer")?.Value;
        if (!string.IsNullOrWhiteSpace(server) && server != "off")
        {
            _events = GetFeed(server, channel);
            InvalidServer = _events is null;
        }
#if DEBUG
        // 仅调试构建可使用本机假仓库；正式构建不包含覆盖发行来源的代码。
        if (Uri.TryCreate(Environment.GetEnvironmentVariable("MODELYX_UPDATE_TEST_ORIGIN"), UriKind.Absolute, out var local)
            && local.Scheme == "http" && local.Host == "127.0.0.1" && local.AbsolutePath == "/" && local.UserInfo == "")
            _api = _web = local;
#endif
    }

    /// <summary>推送站点必须是独立 HTTPS 来源，仅允许本机调试使用明文 HTTP。</summary>
    internal static Uri? GetFeed(string server, ReleaseChannel channel) =>
        Uri.TryCreate(server, UriKind.Absolute, out var origin) && origin.AbsolutePath == "/"
        && origin.UserInfo == "" && origin.Query == "" && origin.Fragment == ""
        && (origin.Scheme == "https" || origin.Scheme == "http" && origin.IsLoopback)
            ? new Uri(origin, $"/api/updates/{channel.ToString().ToLowerInvariant()}")
            : null;

    /// <summary>官方 Windows 每用户安装路径使用 MSI，其余目录继续使用便携包。</summary>
    public bool IsInstalled { get; }

    /// <summary>清单匹配与实际保存共用相同的资产命名规则，禁止采用远程提供的路径。</summary>
    private string AssetName(Version version) => $"Modelyx-{_channel}-{version}-{RuntimeInformation.RuntimeIdentifier}.{(IsInstalled ? "msi" : "zip")}";

    /// <summary>宿主程序集的三段数字版本，忽略源代码提交哈希。</summary>
    public string Current { get; }

    /// <summary>预览版允许升级到相同数字版本的正式版。</summary>
    public bool IsPreview { get; }

    /// <summary>配置错误只关闭推送，手动检查仍可使用。</summary>
    public bool InvalidServer { get; }

    /// <summary>是否配置了长期推送服务，独立于桌面启动检查。</summary>
    public bool Subscribed => _events is not null;

    /// <summary>当前仓库在 GitHub 上的全部发行列表，供没有可用包时人工查看。</summary>
    public Uri ReleasesPage => new(_web, $"{Repository}/releases");

    /// <summary>比较已验证的稳定版本，禁止降级。</summary>
    public bool IsNewer(Version candidate)
    {
        int order = candidate.CompareTo(Version.Parse(Current));
        return order > 0 || IsPreview && order == 0;
    }

    /// <summary>按通道解析规范标签，拒绝前导零、预览后缀、路径和非三段数字。</summary>
    public static Version? ParseTag(ReleaseChannel channel, string? tag)
    {
        string prefix = channel == ReleaseChannel.Desktop ? "v" : "mcp-v";
        if (tag is not { Length: <= 40 } || !tag.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string number = tag[prefix.Length..];
        return Version.TryParse(number, out var version) && version.Build >= 0 && version.Revision < 0
            && version.ToString() == number ? version : null;
    }

    /// <summary>读取两条发行线共用的分页列表，忽略草稿和预览，按数字比较。请求超时或返回异常时交由宿主提示。</summary>
    public async Task<ReleaseInfo?> CheckAsync(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        ReleaseInfo? best = null;
        for (int page = 1; page <= 10; page++)
        {
            var url = new Uri(_api, $"repos/{Repository}/releases?per_page=50&page={page}");
            using var response = await Http.GetAsync(url, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false));
            best = SelectRelease(json.RootElement, best);
            if (json.RootElement.GetArrayLength() < 50 || !response.Headers.TryGetValues("Link", out var links)
                || !links.Any(value => value.Contains("rel=\"next\"", StringComparison.Ordinal))) return best;
        }
        throw new InvalidDataException("发行记录过多，请在发布页查看。");
    }

    /// <summary>检查单页发行记录，在未找到可信资产时仍保留新版信息。标题与正文均不参与 URL 拼接。</summary>
    internal ReleaseInfo? SelectRelease(JsonElement releases, ReleaseInfo? best = null)
    {
        foreach (var item in releases.EnumerateArray())
        {
            if (item.GetProperty("draft").GetBoolean() || item.GetProperty("prerelease").GetBoolean()) continue;
            var tag = item.GetProperty("tag_name").GetString();
            if (ParseTag(_channel, tag) is not { } version || best is not null && version <= best.Version) continue;
            var page = new Uri(_web, $"{Repository}/releases/tag/{tag}");
            var name = AssetName(version);
            var url = new Uri(_web, $"{Repository}/releases/download/{tag}/{name}");
            ReleasePackage? package = null;
            foreach (var asset in item.GetProperty("assets").EnumerateArray())
            {
                if (asset.GetProperty("name").GetString() != name || asset.GetProperty("state").GetString() != "uploaded"
                    || asset.GetProperty("browser_download_url").GetString() != url.AbsoluteUri
                    || !asset.GetProperty("size").TryGetInt64(out long size) || size is <= 0 or > 1073741824
                    || !asset.TryGetProperty("digest", out var digest) || digest.GetString() is not { Length: 71 } hash
                    || !hash.StartsWith("sha256:", StringComparison.Ordinal) || !hash[7..].All(char.IsAsciiHexDigit)) continue;
                package = new(name, url, size, hash[7..]);
                break;
            }
            best = new(version, page, package);
        }
        return best;
    }

    /// <summary>对外只返回可操作的错误分类，避免泄漏系统路径或带临时签名的下载链接。</summary>
    public static string Describe(Exception error) => error switch
    {
        OperationCanceledException => "请求超时，请检查网络后重试。",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests }
            => "GitHub 暂时限制了请求，请稍后重试。",
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } => "暂时无法访问公开发行，请检查发布页。",
        HttpRequestException => "连接发行服务失败，请检查网络后重试。",
        UnauthorizedAccessException or IOException => "读取或保存文件失败，请检查磁盘空间和目录权限。",
        _ => "发行数据或文件校验未通过，请稍后重试。"
    };
}
