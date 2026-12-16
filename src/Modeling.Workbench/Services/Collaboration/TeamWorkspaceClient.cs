using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Modeling.Persistence.Repository.Collaboration;

namespace Modeling.Workbench.Services.Collaboration;

/// <summary>经部署页面的同源地址访问团队 API，浏览器为请求管理登录 Cookie。</summary>
internal sealed class TeamWorkspaceClient : IDisposable
{
    private readonly HttpClient _http;
    private string _route = "";
    private Guid _accountId;

    /// <summary>同一个账号连接复用登录 Cookie，切换团队时替换路由和校验头。</summary>
    public void SelectHosted(Guid? teamId)
    {
        _http.DefaultRequestHeaders.Remove("X-Modelyx-Team");
        _route = teamId is Guid id ? $"/api/account/teams/{id:N}/" : "";
    }

    /// <summary>读取账号服务能力。兼容没有托管账号接口的自部署和旧服务。</summary>
    public async Task<CloudProfile?> ProfileAsync()
    {
        using var response = await _http.GetAsync("/api/account/session");
        return response.StatusCode == HttpStatusCode.NotFound ? null : await ReadAsync<CloudProfile>(response);
    }

    /// <summary>旧标签页不会在浏览器 Cookie 切换后代表新账号提交。</summary>
    public void PinAccount(Guid id)
    {
        _accountId = id;
        _http.DefaultRequestHeaders.Remove("X-Modelyx-Account");
        if (id != Guid.Empty) _http.DefaultRequestHeaders.Add("X-Modelyx-Account", id.ToString("N"));
    }

    /// <summary>账号注册或登录与领取团队席位分离。</summary>
    public Task<CloudProfile> AuthenticateAsync(TeamLogin login, bool register) =>
        PostAsync<CloudProfile>(register ? "/api/account/register" : "/api/account/login", login);

    /// <summary>订阅者创建团队，服务端根据登录身份确定归属。</summary>
    public Task<CloudProfile> CreateAsync(string name) =>
        PostAsync<CloudProfile>("/api/account/teams", new CloudTeamRequest(Name: name));

    /// <summary>受邀人用自己的账号领取团队席位。</summary>
    public Task<CloudProfile> AcceptAsync(string code) =>
        PostAsync<CloudProfile>("/api/account/join", new CloudTeamRequest(Code: code));

    /// <summary>从同一托管站点读取最新套餐，桌面及浏览器不内置价格。</summary>
    public Task<SubscriptionCatalog> PricingAsync() => GetAsync<SubscriptionCatalog>("/api/account/subscriptions");

    /// <summary>提交当前编辑的版本，由服务端识别平台管理员并校验全表。</summary>
    public Task<SubscriptionCatalog> PublishPricingAsync(SubscriptionCatalog catalog) =>
        PostAsync<SubscriptionCatalog>("/api/account/subscriptions", catalog);

    /// <summary>建立独立的团队连接。桌面窗口各自持有 Cookie 容器，登录请求禁止跨站重定向。</summary>
    public TeamWorkspaceClient(Uri site, string key = "")
    {
        if (key.Length > 48 || key.Any(ch => !(ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
            throw new InvalidOperationException("团队工作区标识无效。");
        _http = OperatingSystem.IsBrowser() ? new() : new(new HttpClientHandler { AllowAutoRedirect = false });
        _http.BaseAddress = new Uri(site, key == "" ? "/api/team/" : $"/api/teams/{key}/");
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    /// <summary>返回服务端已确认的团队来源，区分同一标识出现在不同服务的情形。</summary>
    public string Origin(Guid teamId) => _route.Length == 0 ? $"{_http.BaseAddress}{teamId:D}"
        : $"{new Uri(_http.BaseAddress!, _route)}{teamId:D}/{_accountId:N}";

    /// <summary>发现站点公开的工作区，目录不包含客户数据或凭据。</summary>
    public Task<TeamWorkspaceEntry[]> DiscoverAsync() => GetAsync<TeamWorkspaceEntry[]>("/api/workspaces");

    /// <summary>切换工作区时销毁该桌面会话和连接池。</summary>
    public void Dispose() => _http.Dispose();

    /// <summary>读取初始化状态和当前登录身份。</summary>
    public async Task<TeamSession> SessionAsync()
    {
        var session = await GetAsync<TeamSession>("session");
        if (session.TeamId == Guid.Empty) throw new InvalidOperationException("请将团队服务升级到支持工作区标识的版本。");
        _http.DefaultRequestHeaders.Remove("X-Modelyx-Team");
        _http.DefaultRequestHeaders.Add("X-Modelyx-Team", session.TeamId.ToString("D"));
        return session;
    }

    /// <summary>使用一次性凭据初始化团队并登录管理员。</summary>
    public Task<TeamSession> SetupAsync(TeamRegistration request) => PostAsync<TeamSession>("setup", request);

    /// <summary>使用邀请码领取团队账号并登录。</summary>
    public Task<TeamSession> JoinAsync(TeamRegistration request) => PostAsync<TeamSession>("join", request);

    /// <summary>使用现有账号登录并取得会话。</summary>
    public Task<TeamSession> LoginAsync(TeamLogin request) => PostAsync<TeamSession>("login", request);

    /// <summary>清除浏览器当前团队会话。</summary>
    public async Task LogoutAsync()
    {
        using var response = await _http.PostAsJsonAsync(_accountId == Guid.Empty ? "logout" : "/api/account/logout", new System.Text.Json.Nodes.JsonObject(), TeamJsonContext.Default.JsonObject);
        await CheckResponseAsync(response);
    }

    /// <summary>为管理员生成有效期为一天的一次性邀请码。</summary>
    public Task<TeamInvitation> InviteAsync() => PostAsync<TeamInvitation>("invitations", new System.Text.Json.Nodes.JsonObject());

    /// <summary>读取同一团队的成员目录。</summary>
    public Task<TeamMember[]> MembersAsync() => GetAsync<TeamMember[]>("members");

    /// <summary>查询服务端核定的席位、有效期和云空间用量。</summary>
    public Task<TeamSubscriptionStatus> SubscriptionAsync() => GetAsync<TeamSubscriptionStatus>("subscription");

    /// <summary>由管理员释放指定普通成员的席位。</summary>
    public async Task RemoveMemberAsync(string id)
    {
        using var response = await _http.DeleteAsync($"{_route}members/{id}");
        await CheckResponseAsync(response);
    }

    /// <summary>读取已签入的共享模型摘要。</summary>
    public Task<SharedModelSummary[]> ModelsAsync() => GetAsync<SharedModelSummary[]>("models");

    /// <summary>取得成员要编辑的最新版本及其提交基线。</summary>
    public Task<SharedModelSnapshot> OpenAsync(string id) => GetAsync<SharedModelSnapshot>($"models/{id}");

    /// <summary>读取指定模型的共享版本元数据。</summary>
    public Task<SharedModelRevision[]> HistoryAsync(string id) => GetAsync<SharedModelRevision[]>($"models/{id}/history");

    /// <summary>提交编辑快照，如果基线已落后由服务端拒绝发布。</summary>
    public Task<SharedModelSummary> CommitAsync(string id, SharedModelCommit request) =>
        PostAsync<SharedModelSummary>($"models/{id}/commit", request);

    /// <summary>按稳定成员标识设置文件或父目录权限。</summary>
    public Task<JsonElement> AccessAsync(string id, ModelAccessChange change) => PostAsync<JsonElement>($"models/{id}/access", change);
    /// <summary>只读下载指定历史快照。</summary>
    public Task<SharedModelSnapshot> RevisionAsync(string id, RevisionRequest request) => PostAsync<SharedModelSnapshot>($"models/{id}/revision", request);
    /// <summary>将指定旧快照发布为新版本。</summary>
    public Task<SharedModelSummary> RestoreAsync(string id, RevisionRequest request) => PostAsync<SharedModelSummary>($"models/{id}/restore", request);
    /// <summary>提交待审快照。</summary>
    public Task<ReviewSnapshot> StageAsync(string id, SharedModelCommit request) => PostAsync<ReviewSnapshot>($"models/{id}/review", request);
    /// <summary>管理员取回待审快照。</summary>
    public Task<ReviewSnapshot> PendingAsync(string id) => GetAsync<ReviewSnapshot>($"models/{id}/review");
    /// <summary>仅审批已经查看的那一份变更。</summary>
    public Task<SharedModelSummary> DecideAsync(string id, ReviewDecision request) => PostAsync<SharedModelSummary>($"models/{id}/decision", request);

    /// <summary>读取团队资源并验证服务端响应。</summary>
    private async Task<T> GetAsync<T>(string route)
    {
        using var response = await _http.GetAsync(route.StartsWith('/') ? route : _route + route);
        return await ReadAsync<T>(response);
    }

    /// <summary>将团队操作编码为同源 JSON 请求并验证响应。</summary>
    private async Task<T> PostAsync<T>(string route, object request)
    {
        using var body = JsonContent.Create(request, TeamJsonContext.Default.GetTypeInfo(request.GetType())
            ?? throw new JsonException("未登记的团队请求类型。"));
        using var response = await _http.PostAsync(route.StartsWith('/') ? route : _route + route, body);
        return await ReadAsync<T>(response);
    }

    /// <summary>在 HTTP 操作成功后读取预期的强类型结果。</summary>
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        await CheckResponseAsync(response);
        var contract = TeamJsonContext.Default.GetTypeInfo(typeof(T)) as System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>
            ?? throw new JsonException("未登记的团队响应类型。");
        return await response.Content.ReadFromJsonAsync(contract) ?? throw new JsonException("团队服务没有返回数据。");
    }

    /// <summary>获取服务器提供的错误提示，并为常见会话失败提供可读信息。</summary>
    private static async Task CheckResponseAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        string? message = null;
        if (response.Content.Headers.ContentType?.MediaType == "application/json")
        {
            var detail = await response.Content.ReadFromJsonAsync(TeamJsonContext.Default.JsonElement);
            if (detail.ValueKind == JsonValueKind.Object && detail.TryGetProperty("message", out var value))
                message = value.GetString();
        }

        throw new TeamApiException(response.StatusCode, message ?? (response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "请先登录团队。",
            HttpStatusCode.Forbidden => "当前账号没有执行此操作的权限。",
            HttpStatusCode.NotFound => "当前站点未启用团队仓库，或共享模型已不可用。",
            HttpStatusCode.TooManyRequests => "登录或注册操作过于频繁，请稍后再试。",
            _ => $"团队服务返回错误（HTTP {(int)response.StatusCode}）。"
        }));
    }
}
