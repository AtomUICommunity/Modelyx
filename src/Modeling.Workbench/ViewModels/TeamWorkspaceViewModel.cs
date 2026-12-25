using System.Net;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Persistence.Repository.Collaboration;
using Modeling.Workbench.Services.Collaboration;

namespace Modeling.Workbench.ViewModels;

/// <summary>在共享的工作台管理团队账号、邀请、模型目录及提交，文档编辑仍交给已有会话。</summary>
public sealed partial class TeamWorkspaceViewModel(ModelWorkspaceViewModel workspace) : ObservableObject
{
    private TeamWorkspaceClient? _client;
    private TeamSession _session = new(null, null, false);
    private WorkbenchViewModel? _commitTarget;

    private Uri? _page;
    private Uri? _site;

    /// <summary>桌面和同源浏览器均可打开团队窗口。</summary>
    public bool IsAvailable => !OperatingSystem.IsBrowser() || _page is not null;

    /// <summary>桌面可配置云服务或自托管站点；浏览器固定使用当前站点。</summary>
    public bool CanEditAddress => _page is null && !OperatingSystem.IsBrowser();

    /// <summary>当前窗口使用的服务地址，云地址可由桌面部署配置预填。</summary>
    [ObservableProperty] private string _serviceAddress = OperatingSystem.IsBrowser() ? "" : Environment.GetEnvironmentVariable("MODELYX_CLOUD_URL") ?? "";

    /// <summary>选择服务阶段，仅在确认地址并完成团队发现后展示账号表单。</summary>
    [ObservableProperty] private bool _isChoosingSite = true;

    /// <summary>服务器已确认没有可用的团队订阅，允许重新发现。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ConnectLabel))] private bool _needsSubscription;

    /// <summary>首次定位服务或在管理员导入授权后重新检查。</summary>
    public string ConnectLabel => NeedsSubscription ? "重新检查团队订阅" : "连接团队服务";

    /// <summary>当前站点有独立的云工作区供选择。</summary>
    [ObservableProperty] private bool _isChoosingTeam;

    /// <summary>服务站点公开的云工作区。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasLegacyTeams))] private IReadOnlyList<TeamWorkspaceEntry> _entries = [];

    /// <summary>用户选中的云团队，只有进入该工作区后才可发送账号凭据。</summary>
    [ObservableProperty] private TeamWorkspaceEntry? _selectedEntry;

    /// <summary>当前服务与目录键，在输入密码前展示连接目标。</summary>
    [ObservableProperty] private string _connectionLabel = "";

    /// <summary>当前文档绑定的来源同时包含服务地址、团队路由和持久标识。</summary>
    internal string Origin => _client is not null && _session.TeamId != Guid.Empty
        ? _client.Origin(_session.TeamId) : throw new InvalidOperationException("请先连接团队工作区。");

    /// <summary>团队窗口是否覆盖工作台。</summary>
    [ObservableProperty] private bool _isOpen;

    /// <summary>等待服务器期间禁止重复提交或切换表单。</summary>
    [ObservableProperty] private bool _isBusy;

    /// <summary>读取成功后显示初始化、访客或成员界面。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NeedsSetup), nameof(NeedsLogin), nameof(IsSignedIn))]
    private bool _isConnected;

    /// <summary>访客是否正在使用邀请表单。</summary>
    [ObservableProperty] private bool _isJoining;

    /// <summary>是否显示当前活动文档的提交表单。</summary>
    [ObservableProperty] private bool _isCommitting;

    /// <summary>在线团队尚无管理员，需要初始化。</summary>
    public bool NeedsSetup => IsConnected && _session.TeamName is null;

    /// <summary>已初始化的团队正在等待成员登录。</summary>
    public bool NeedsLogin => IsConnected && _session.TeamName is not null && _session.UserName is null;

    /// <summary>当前会话是服务端已确认的团队成员。</summary>
    public bool IsSignedIn => IsConnected && _session.UserName is not null;

    /// <summary>用户是否可签发邀请码。</summary>
    public bool IsAdmin => IsSignedIn && _session.IsAdmin;

    /// <summary>供窗口标题显示的服务端团队名称。</summary>
    public string TeamTitle => _session.TeamName ?? Localization.UiText.Get("TeamWorkspaceTitle");

    /// <summary>显示当前登录账号和服务端赋予的团队身份。</summary>
    public string AccountLabel => $"{_session.UserName} · {Localization.UiText.Translate(_session.IsAdmin ? "管理员" : "成员")}";

    /// <summary>仅刷新内置标题和角色，不翻译团队名和用户名。</summary>
    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(TeamTitle));
        OnPropertyChanged(nameof(AccountLabel));
    }

    /// <summary>首次部署时管理员填写的团队名称。</summary>
    [ObservableProperty] private string _newTeamName = "Modelyx 团队";

    /// <summary>登录或接受邀请使用的团队账号。</summary>
    [ObservableProperty] private string _userName = "";

    /// <summary>仅在账号表单和送出请求期间保留的密码。</summary>
    [ObservableProperty] private string _password = "";

    /// <summary>初始化码或一次性邀请码。</summary>
    [ObservableProperty] private string _accessCode = "";

    /// <summary>最近一次签发且尚可复制的邀请码。</summary>
    [ObservableProperty] private string _invitationCode = "";

    /// <summary>目录模型按服务端名称排序，刷新时保持已选目标。</summary>
    [ObservableProperty] private IReadOnlyList<SharedModelSummary> _models = [];

    /// <summary>当前待打开或查看历史的目录模型。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedModel))] private SharedModelSummary? _selectedModel;

    /// <summary>当前有选中项时，可打开模型或查看其版本历史。</summary>
    public bool HasSelectedModel => SelectedModel is not null;

    /// <summary>当前模型的版本列表，最近一次提交排在最上方。</summary>
    [ObservableProperty] private IReadOnlyList<SharedModelRevision> _history = [];

    /// <summary>团队成员名称及各自的管理员状态。</summary>
    [ObservableProperty] private IReadOnlyList<TeamMember> _members = [];

    /// <summary>由管理员选中的成员，移除操作使用其稳定账号标识。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanRemoveMember))] private TeamMember? _selectedMember;

    /// <summary>选中普通成员时开放管理员移除操作。</summary>
    public bool CanRemoveMember => IsAdmin && SelectedMember is { IsAdmin: false };

    /// <summary>显示已用席位、团队存储归属及当前订阅的到期日。</summary>
    [ObservableProperty] private string _subscriptionLabel = "";

    /// <summary>提交时填写的变更概要，由服务端存入该版本历史。</summary>
    [ObservableProperty] private string _commitMessage = "";

    /// <summary>提示即将发布到共享仓库的模型名称。</summary>
    [ObservableProperty] private string _commitTitle = "";

    /// <summary>窗口提示和业务错误，例如首次连接失败或版本冲突。</summary>
    [ObservableProperty] private string _status = "";

    /// <summary>通过当前页面配置团队服务，桌面保持本地工作区。</summary>
    internal void ConnectToPage(Uri page)
    {
        _page = new Uri(page.GetLeftPart(UriPartial.Authority));
        ServiceAddress = _page.AbsoluteUri;
        OnPropertyChanged(nameof(IsAvailable));
    }

    /// <summary>打开工作区并复用该窗口的会话，网页首次进入时自动发现同源团队。</summary>
    [RelayCommand]
    private async Task ShowAsync()
    {
        if (IsBusy) return;
        CancelCommit();
        IsOpen = true;
        if (IsChoosingSite && _page is not null) await ConnectAsync();
        else if (IsAccountPanel) await MyAccountAsync();
        else if (!IsChoosingSite && !IsChoosingTeam) await RunAsync(LoadSessionAsync);
    }

    /// <summary>验证服务地址，发现云团队或直接连接唯一的自部署团队。</summary>
    [RelayCommand]
    private async Task ConnectAsync()
    {
        if (IsBusy) return;
        if (_page is null && (!Uri.TryCreate(ServiceAddress.Trim(), UriKind.Absolute, out var address)
            || !(address.Scheme == "https" || address.Scheme == "http" && address.IsLoopback)
            || address.UserInfo.Length != 0 || address.AbsolutePath != "/" || address.Query.Length != 0 || address.Fragment.Length != 0))
        {
            Status = "请输入团队站点的 HTTPS 地址。本机开发也可使用 HTTP 环回地址。";
            return;
        }
        _site = _page ?? new Uri(ServiceAddress.Trim());
        _client?.Dispose();
        _client = new(_site);
        await RunAsync(async client =>
        {
            var profile = await client.ProfileAsync();
            try { Entries = await client.DiscoverAsync(); }
            catch (TeamApiException error) when (profile is not null && error.StatusCode == HttpStatusCode.PaymentRequired)
            {
                Entries = [];
            }
            HasAccounts = profile is not null;
            if (profile is not null && (profile.UserName is not null || Entries.Count == 0))
            {
                ShowProfile(client, profile);
                return;
            }
            NeedsSubscription = false;
            if (Entries.Count == 0) throw new InvalidOperationException("该站点没有可连接的工作区。");
            SelectedEntry = Entries[0];
            IsChoosingSite = false;
            IsChoosingTeam = true;
            if (Entries.Count == 1) await EnterSelectedAsync();
        });
    }

    /// <summary>用单独的 HTTP 客户端进入选定团队，使桌面窗口间的 Cookie 相互隔离。</summary>
    [RelayCommand]
    private Task EnterTeamAsync() => RunAsync(_ => EnterSelectedAsync());

    /// <summary>加载用户选定团队的身份与订阅上下文。</summary>
    private async Task EnterSelectedAsync()
    {
        if (_site is null || SelectedEntry is not { } entry) return;
        _client?.Dispose();
        _client = new(_site, entry.Key);
        ConnectionLabel = $"{_site.Authority} · {entry.Name}";
        await LoadSessionAsync(_client);
        IsChoosingTeam = false;
    }

    /// <summary>重新读取当前登录身份及可访问的团队目录。</summary>
    private async Task LoadSessionAsync(TeamWorkspaceClient client)
    {
        ApplySession(await client.SessionAsync());
        if (IsSignedIn) await RefreshDirectoryAsync(client);
        else ClearDirectory();
    }

    /// <summary>切换连接时清除账号表单、目录、提交目标和桌面 Cookie，保留已打开文档及其来源绑定。</summary>
    [RelayCommand]
    private void ChangeSite()
    {
        if (IsBusy) return;
        _client?.Dispose();
        _client = null;
        ClosePricing();
        HasAccounts = IsAccountPanel = InHostedTeam = false;
        Account = null;
        MyTeam = null;
        CancelImport();
        ApplySession(new(null, null, false));
        IsConnected = IsChoosingTeam = IsJoining = NeedsSubscription = false;
        IsChoosingSite = true;
        ConnectionLabel = UserName = "";
        ClearDirectory();
        Entries = [];
        SelectedEntry = null;
        CancelCommit();
    }

    /// <summary>关闭窗口并清除没有提交的登录表单和临时邀请码。</summary>
    [RelayCommand]
    private void Close()
    {
        if (IsBusy) return;
        IsOpen = false;
        ClosePricing();
        CancelImport();
        CancelCommit();
        IsJoining = false;
        Password = AccessCode = InvitationCode = "";
    }

    /// <summary>初始化由当前服务器托管的团队并登录首任管理员。</summary>
    [RelayCommand]
    private Task SetupAsync() => AuthenticateAsync(client => client.SetupAsync(new(UserName, Password, AccessCode, NewTeamName)));

    /// <summary>用受邀账号加入团队，成功后直接进入共享模型目录。</summary>
    [RelayCommand]
    private Task JoinAsync() => AuthenticateAsync(client => client.JoinAsync(new(UserName, Password, AccessCode)));

    /// <summary>使用已经建立的账号登录团队。</summary>
    [RelayCommand]
    private Task LoginAsync() => AuthenticateAsync(client => client.LoginAsync(new(UserName, Password)));

    /// <summary>在登录和受邀注册之间切换，清除另一种表单的密码和凭据。</summary>
    [RelayCommand]
    private void ToggleJoin()
    {
        IsJoining = !IsJoining;
        Password = AccessCode = "";
        Status = "";
    }

    /// <summary>退出当前团队账号，保留工作台中尚未提交的编辑会话。</summary>
    [RelayCommand]
    private Task LogoutAsync() => RunAsync(async client =>
    {
        await client.LogoutAsync();
        if (InHostedTeam || IsAccountPanel)
        {
            ShowProfile(client, Anonymous);
            return;
        }
        CancelImport();
        ApplySession(new(_session.TeamName, null, false, _session.TeamId));
        ClearDirectory();
    });

    /// <summary>清除上个成员可见的目录、历史、邀请码和表单凭据。</summary>
    private void ClearDirectory()
    {
        SelectedNode = null;
        SelectedModel = null;
        SelectedMember = null;
        Models = [];
        Members = [];
        History = [];
        Password = AccessCode = SubscriptionLabel = InvitationCode = "";
    }

    /// <summary>生成可复制给同事的一次性邀请码。</summary>
    [RelayCommand]
    private Task InviteAsync() => RunAsync(async client =>
    {
        TeamInvitation invitation = await client.InviteAsync();
        InvitationCode = invitation.Code;
        Status = $"邀请码有效至 {invitation.ExpiresAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}，只能使用一次。";
    });

    /// <summary>刷新成员目录和共享模型的最新版本号。</summary>
    [RelayCommand]
    private Task RefreshAsync() => RunAsync(RefreshDirectoryAsync);

    /// <summary>移除管理员明确选中的普通成员，随后从服务端重新读取席位。</summary>
    [RelayCommand]
    private Task RemoveMemberAsync() => RunAsync(async client =>
    {
        if (!CanRemoveMember || SelectedMember is not { } member) return;
        await client.RemoveMemberAsync(member.Id);
        await RefreshDirectoryAsync(client);
        Status = $"已移除 {member.UserName}，该席位已释放。";
    });

    /// <summary>以已有的模型创建向导建立共享草稿。第一次提交时才上传草稿内容。</summary>
    [RelayCommand]
    private void NewSharedModel()
    {
        if (!IsSignedIn || IsBusy || workspace.ActiveDocument is not { } document) return;
        Close();
        document.ShowNewSharedModel(Origin);
    }

    /// <summary>打开服务器当前版本，过时且有修改的副本保留在原页签。</summary>
    [RelayCommand]
    private Task OpenSelectedAsync() => RunAsync(async client =>
    {
        if (SelectedModel is not { } model || workspace.ActiveDocument is not { } host) return;
        SharedModelSnapshot snapshot = await client.OpenAsync(model.Id);
        host.OpenSharedModel(snapshot, Origin);
        IsOpen = false;
    });

    /// <summary>查询当前列表项的版本历史。</summary>
    [RelayCommand]
    private Task ShowHistoryAsync() => RunAsync(async client =>
    {
        if (SelectedModel is not { } model) return;
        var history = await client.HistoryAsync(model.Id);
        if (SelectedModel == model) History = history;
    });

    /// <summary>清除先前列表项的历史，防止它被当成新选中模型的记录。</summary>
    partial void OnSelectedModelChanged(SharedModelSummary? value)
    {
        History = [];
        SelectedRevision = null;
        PendingReview = null;
        ApplyToFolder = false;
    }

    /// <summary>打开当前模型的提交说明表单。已有本地模型也可显式发布一份共享副本。</summary>
    [RelayCommand]
    private async Task ShowCommitAsync()
    {
        if (!workspace.HasDocuments || workspace.ActiveDocument is not { } document || IsBusy) return;
        await ShowAsync();
        if (!IsSignedIn) return;
        BeginCommit(document);
    }

    /// <summary>从已打开的团队窗口进入当前文档的提交表单。</summary>
    [RelayCommand]
    private void CommitCurrentModel()
    {
        if (IsSignedIn && workspace.HasDocuments && workspace.ActiveDocument is { } document)
            BeginCommit(document);
        else
            Status = "请先新建或打开一个模型。";
    }

    /// <summary>返回模型列表，保留文档的本地编辑状态。</summary>
    [RelayCommand]
    private void CancelCommit()
    {
        IsCommitting = false;
        _commitTarget = null;
        Status = "";
    }

    /// <summary>提交当前共享草稿或已有模型，成功后立即显示该模型的版本历史。</summary>
    [RelayCommand]
    private Task SubmitAsync() => RunAsync(async client =>
    {
        if (_commitTarget is not { } document || !workspace.Documents.Contains(document)) return;
        string message = CommitMessage.Trim();
        if (message.Length is < 1 or > 250)
        {
            Status = "请填写 1–250 个字符的提交说明。";
            return;
        }

        var snapshot = document.CurrentDocument;
        string id = document.GetSharedModelId(Origin);
        string? path = string.IsNullOrWhiteSpace(CommitPath) ? null : CommitPath.Trim();
        var summary = await client.CommitAsync(id, new(document.SharedBaseVersion, message, document.SerializeSharedModel(snapshot), path));

        // 先更新已确认的提交基线。即使刷新历史失败，同一编辑会话也不会误用旧的基线重试。
        document.SetSharedCommitVersion(summary, snapshot);
        CancelCommit();
        Models = Models.Where(existing => existing.Id != id).Append(summary).OrderBy(item => item.Name).ToArray();
        SelectedNode = SharedDirectoryNode.Find(DirectoryRoots, summary.Id);
        Status = $"已提交 {summary.Name} v1.{summary.Version}。";
        History = await client.HistoryAsync(id);
        await RefreshSubscriptionAsync(client);
    });

    /// <summary>记录本次提交目标，查看其他模型时不会意外换掉待提交文档。</summary>
    private void BeginCommit(WorkbenchViewModel document)
    {
        if (document.IsHistoricalPreview)
        {
            Status = "历史预览不能直接提交，请由管理员从团队历史恢复为新版本。";
            return;
        }
        if (document.SharedOrigin is { } source && source != Origin)
        {
            Status = "该文档属于其他团队工作区，请切换回原工作区提交。";
            return;
        }
        _commitTarget = document;
        CommitPath = document.SharedRelativePath ?? "";
        CanSetCommitPath = document.SharedBaseVersion == 0;
        CommitTitle = document.DocumentDisplayName;
        CommitMessage = "";
        Status = "";
        IsCommitting = true;
    }

    /// <summary>验证账号后刷新可编辑的模型与成员列表，并清除注册凭据。</summary>
    private Task AuthenticateAsync(Func<TeamWorkspaceClient, Task<TeamSession>> action) => RunAsync(async client =>
    {
        ApplySession(await action(client));
        Password = AccessCode = "";
        IsJoining = false;
        await RefreshDirectoryAsync(client);
    });

    /// <summary>把服务端会话映射为界面状态，客户端无权自行切换管理员身份。</summary>
    private void ApplySession(TeamSession session)
    {
        _session = session;
        IsConnected = true;
        OnPropertyChanged(nameof(NeedsSetup));
        OnPropertyChanged(nameof(NeedsLogin));
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(IsAdmin));
        OnPropertyChanged(nameof(CanRemoveMember));
        OnPropertyChanged(nameof(TeamTitle));
        OnPropertyChanged(nameof(AccountLabel));
    }

    /// <summary>恢复已有模型选择，避免刷新后意外向另一份文档提交。</summary>
    private async Task RefreshDirectoryAsync(TeamWorkspaceClient client)
    {
        string? selected = SelectedModel?.Id;
        Models = await client.ModelsAsync();
        SelectedNode = selected is null ? null : SharedDirectoryNode.Find(DirectoryRoots, selected);
        Members = await client.MembersAsync();
        SelectedMember = null;
        await RefreshSubscriptionAsync(client);
    }

    /// <summary>将签名授权对应的席位和存储用量呈现给成员，客户自管存储只显示归属。</summary>
    private async Task RefreshSubscriptionAsync(TeamWorkspaceClient client)
    {
        var subscription = await client.SubscriptionAsync();
        string storage = subscription.CloudBytes is long limit
            ? $"Modelyx 云空间 {subscription.UsedCloudBytes:N0} / {limit:N0} 字节"
            : "客户自管存储";
        SubscriptionLabel = $"{Plan(subscription)} · 团队席位 {Members.Count} / {subscription.SeatLimit} · {storage} · 有效至 {subscription.ExpiresAt.ToLocalTime():yyyy-MM-dd HH:mm}";
    }

    /// <summary>串行执行一次同源请求，服务端拒绝时将错误留在窗口供用户处置。</summary>
    private async Task RunAsync(Func<TeamWorkspaceClient, Task> action)
    {
        if (IsBusy || _client is not { } client) return;
        IsBusy = true;
        Status = "";
        try { await action(client); }
        catch (TeamApiException error)
        {
            // 文件级拒绝不表示云账号或整个团队的会话失效。
            if (error.StatusCode == HttpStatusCode.Forbidden && error.Message.StartsWith("此文件", StringComparison.Ordinal))
            {
                Status = error.Message;
                return;
            }
            if (InHostedTeam || IsAccountPanel)
            {
                if (error.StatusCode == HttpStatusCode.Unauthorized)
                    ShowProfile(client, Anonymous);
                else if (error.StatusCode == HttpStatusCode.PaymentRequired ||
                    (InHostedTeam && error.StatusCode == HttpStatusCode.Forbidden))
                {
                    // 仅目标团队的订阅或成员资格失效，重新取得其他仍可访问的团队和个人授权。
                    try { ShowProfile(client, await client.ProfileAsync() ?? Anonymous); }
                    catch (Exception retry) when (retry is HttpRequestException or TaskCanceledException or JsonException or TeamApiException)
                    {
                        ShowProfile(client, Anonymous);
                    }
                }
                Status = error.Message;
                return;
            }
            if (error.StatusCode == HttpStatusCode.PaymentRequired)
            {
                CancelImport();
                ApplySession(new(null, null, false));
                IsConnected = IsChoosingTeam = IsJoining = false;
                IsChoosingSite = NeedsSubscription = true;
                Entries = [];
                SelectedEntry = null;
                ConnectionLabel = UserName = "";
                ClearDirectory();
                CancelCommit();
            }
            if (error.StatusCode == HttpStatusCode.Unauthorized && IsSignedIn)
            {
                CancelImport();
                ApplySession(new(_session.TeamName, null, false, _session.TeamId));
                ClearDirectory();
                CancelCommit();
            }
            Status = error.Message;
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or InvalidOperationException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            Status = error is InvalidOperationException or IOException or UnauthorizedAccessException ? error.Message : "团队服务暂时无法访问，请刷新或稍后重试。";
        }
        finally { IsBusy = false; }
    }
}
