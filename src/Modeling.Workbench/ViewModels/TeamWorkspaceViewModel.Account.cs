using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Persistence.Repository.Collaboration;
using Modeling.Workbench.Services.Collaboration;

namespace Modeling.Workbench.ViewModels;

/// <summary>托管账号与个人工作区列表。不为旧团队成员推断全局身份。</summary>
public sealed partial class TeamWorkspaceViewModel
{
    private static readonly CloudProfile Anonymous = new(null, default, default, [], null, false, null);

    /// <summary>当前站点支持独立的托管账号。</summary>
    [ObservableProperty] private bool _hasAccounts;

    /// <summary>显示独立账号入口，在旧工作区仍可切回此入口。</summary>
    [ObservableProperty] private bool _isAccountPanel;

    /// <summary>当前团队使用全局账号身份。</summary>
    [ObservableProperty] private bool _inHostedTeam;

    /// <summary>服务端返回的个人订阅和可访问团队。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasAccount), nameof(HasTeams), nameof(CanCreateTeam),
        nameof(AccountSummary), nameof(SubscriptionIds), nameof(CanManageSubscriptions))]
    private CloudProfile? _account;

    /// <summary>托管团队选择独立于旧站点的工作区选择。</summary>
    [ObservableProperty] private TeamWorkspaceEntry? _myTeam;

    /// <summary>同一站点还提供按团队独立登录的已登记工作区。</summary>
    public bool HasLegacyTeams => Entries.Count > 0;

    /// <summary>账号身份与当前是否已进入团队无关。</summary>
    public bool HasAccount => Account?.UserName is not null;

    /// <summary>个人工作区列表只显示已获授权且仍是成员的团队。</summary>
    public bool HasTeams => Account?.Teams.Length > 0;

    /// <summary>当前订阅尚有一个未创建的团队。</summary>
    public bool CanCreateTeam => Account is { Subscription: not null, OwnsTeam: false };

    /// <summary>用于在订阅签发时核对归属的两个公开标识。</summary>
    public string SubscriptionIds => $"账号 ID  {Account?.AccountId:N}    订阅团队 ID  {Account?.ReservedTeamId:N}";

    /// <summary>显示签名内实际生效的档位和容量。</summary>
    public string AccountSummary => Account?.Subscription is { } plan
        ? $"{Plan(plan)} · {plan.SeatLimit} 个席位 · 云空间 {plan.UsedCloudBytes:N0} / {plan.CloudBytes:N0} 字节 · 有效至 {plan.ExpiresAt:yyyy-MM-dd}"
        : Account?.OwnsTeam == true ? Account.SubscriptionMessage ?? "请续订团队订阅。"
        : "尚未开通团队订阅。请联系管理员开通后刷新订阅，或使用邀请码加入他人的团队。";

    /// <summary>基础档包含管理员在内共 20 席，容量独立于人数。</summary>
    private static string Plan(TeamSubscriptionStatus plan) => plan.SeatLimit == 20 ? "基础档" : $"{plan.SeatLimit} 人档";

    /// <summary>退出当前工作区并丢弃旧目录、临时凭据及提交目标。</summary>
    private void ShowProfile(TeamWorkspaceClient client, CloudProfile profile)
    {
        ClosePricing();
        CancelImport();
        CancelCommit();
        ClearDirectory();
        ApplySession(new(null, null, false));
        IsChoosingSite = IsChoosingTeam = IsConnected = IsJoining = InHostedTeam = NeedsSubscription = false;
        client.SelectHosted(null);
        client.PinAccount(profile.AccountId);
        if (Account?.AccountId != profile.AccountId) NewTeamName = "Modelyx 团队";
        var previousKey = MyTeam?.Key;
        UserName = "";
        Account = profile;
        MyTeam = profile.Teams.FirstOrDefault(entry => entry.Key == previousKey) ?? profile.Teams.FirstOrDefault();
        ConnectionLabel = $"{_site?.Authority} · Modelyx 账号 {profile.UserName}";
        IsAccountPanel = true;
    }

    /// <summary>从已选团队返回，或在管理员安装授权后重新检查。</summary>
    [RelayCommand]
    private Task MyAccountAsync() => RunAsync(async client =>
        ShowProfile(client, await client.ProfileAsync() ?? throw new InvalidOperationException("此服务没有托管账号入口。")));

    /// <summary>保留显式使用旧团队身份的路径。</summary>
    [RelayCommand]
    private void LegacyTeams()
    {
        if (IsBusy || _site is null) return;
        ClosePricing();
        _client?.Dispose();
        _client = new(_site);
        Account = null;
        ClearDirectory();
        UserName = "";
        SelectedEntry = Entries.FirstOrDefault();
        IsAccountPanel = false;
        IsChoosingTeam = true;
        ConnectionLabel = _site.Authority;
    }

    /// <summary>首次注册后直接进入个人页，不自动建立团队。</summary>
    [RelayCommand]
    private Task RegisterAsync() => SignInAsync(true);

    /// <summary>已有账号登录，未订阅也能使用邀请码。</summary>
    [RelayCommand]
    private Task AccountLoginAsync() => SignInAsync(false);

    /// <summary>无论验证结果如何都清除密码。</summary>
    private Task SignInAsync(bool register) => RunAsync(async client =>
    {
        try { ShowProfile(client, await client.AuthenticateAsync(new(UserName, Password), register)); }
        finally { Password = ""; }
    });

    /// <summary>只向服务端提交名称，不能指定其他账号或团队。</summary>
    [RelayCommand]
    private Task CreateTeamAsync() => RunAsync(async client =>
    {
        var profile = await client.CreateAsync(NewTeamName);
        ShowProfile(client, profile);
        MyTeam = profile.Teams.FirstOrDefault(entry => entry.Key == profile.ReservedTeamId.ToString("N"));
    });

    /// <summary>领取邀请后显示自己的团队列表。</summary>
    [RelayCommand]
    private Task AcceptInvitationAsync() => RunAsync(async client =>
    {
        var known = Account!.Teams.Select(entry => entry.Key).ToHashSet();
        var profile = await client.AcceptAsync(AccessCode);
        ShowProfile(client, profile);
        MyTeam = profile.Teams.FirstOrDefault(entry => !known.Contains(entry.Key)) ?? MyTeam;
    });

    /// <summary>使用当前账号进入选中的工作区，不重复申请席位。</summary>
    [RelayCommand]
    private Task EnterHostedAsync() => RunAsync(async client =>
    {
        if (MyTeam is not { } entry || !Guid.TryParseExact(entry.Key, "N", out var id)) return;
        client.SelectHosted(id);
        InHostedTeam = true;
        IsAccountPanel = false;
        try { await LoadSessionAsync(client); }
        catch
        {
            ShowProfile(client, Account!);
            throw;
        }
        ConnectionLabel = $"{_site?.Authority} · {entry.Name}";
    });
}
