using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Modeling.Application.Contracts;
using Modeling.Application.Serialization;
using Modeling.Domain.Shared;

namespace Modeling.Browser.ReverseEngineering;

/// <summary>
/// 通过随工作台部署的同源目录网关读取 SQL Server 数据库结构。
/// </summary>
internal sealed class BrowserSqlServerCatalogReader : ILiveDatabaseCatalogReader
{
    private static readonly HttpClient Client = new();
    private readonly Uri _endpoint;

    /// <summary>
    /// 创建只可访问指定同源目录入口的读取器。
    /// </summary>
    /// <param name="endpoint">从受信页面地址计算出的固定目录请求地址。</param>
    private BrowserSqlServerCatalogReader(Uri endpoint) => _endpoint = endpoint;

    /// <summary>
    /// 在页面启用目录网关且可以安全发送密钥时创建读取器。
    /// </summary>
    /// <param name="pageUrl">工作台当前页面的浏览器地址。</param>
    /// <returns>启用时返回读取器，普通静态托管或非本地明文页面返回空。</returns>
    public static BrowserSqlServerCatalogReader? FromPageUrl(string? pageUrl)
    {
        if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri? page)
            || (page.Scheme != Uri.UriSchemeHttps && (page.Scheme != Uri.UriSchemeHttp || !page.IsLoopback))
            || !page.Query.TrimStart('?').Split('&').Contains("catalog=live", StringComparer.Ordinal))
        {
            return null;
        }

        return new BrowserSqlServerCatalogReader(new Uri(page, "./api/sqlserver/catalog"));
    }

    /// <inheritdoc />
    public Task<DatabaseCatalogSnapshot> ReadAsync(string credential, string? schema, CancellationToken cancellationToken = default)
        => ReadAsync(DatabaseDialectKind.SqlServer, credential, schema, cancellationToken);

    /// <summary>只使用部署站点预定义的同源目录端点，每个驱动独立认证。</summary>
    public async Task<DatabaseCatalogSnapshot> ReadAsync(DatabaseDialectKind dialect, string credential, string? schema, CancellationToken cancellationToken = default)
    {
        string? selectedSchema = string.IsNullOrWhiteSpace(schema) ? null : schema.Trim();
        if (selectedSchema is { Length: > 128 })
        {
            throw new InvalidOperationException("架构名称超过 SQL Server 的标识符长度。");
        }

        if (dialect is not (DatabaseDialectKind.SqlServer or DatabaseDialectKind.PostgreSql or DatabaseDialectKind.MySql))
            throw new InvalidOperationException("不支持所选目录类型。");
        var endpoint = new Uri(_endpoint, $"../{dialect.ToString().ToLowerInvariant()}/catalog");
        Uri uri = selectedSchema is null ? endpoint : new UriBuilder(endpoint)
        {
            Query = $"schema={Uri.EscapeDataString(selectedSchema)}"
        }.Uri;
        try
        {
            // 每次请求独立设置密钥，避免它进入 URL、共享请求头或序列化数据。
            using HttpRequestMessage request = new(HttpMethod.Get, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential.Trim());
            using HttpResponseMessage response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => "目录网关访问密钥无效。",
                    HttpStatusCode.NotFound => "当前站点未部署 数据库目录网关。",
                    _ => "数据库目录网关暂时无法读取目录。请核对网关与数据库连接状态。"
                });
            }

            DatabaseCatalogSnapshot? snapshot = await response.Content.ReadFromJsonAsync(
                CatalogSnapshotJsonContext.Default.DatabaseCatalogSnapshot, cancellationToken);
            // 目录筛选字段和返回范围必须一致，避免把误配或残缺响应当成全库结果。
            if (snapshot?.Dialect != dialect
                || !string.Equals(snapshot.SchemaFilter, selectedSchema, StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(snapshot.SourceName))
            {
                throw new InvalidOperationException("目录网关返回的方言或架构范围无效。");
            }

            return snapshot;
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("目录网关访问密钥的格式无效。");
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("目录网关返回的目录格式无效。");
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("无法连接当前站点的 数据库目录网关。");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("数据库目录网关读取超时。");
        }
    }
}
