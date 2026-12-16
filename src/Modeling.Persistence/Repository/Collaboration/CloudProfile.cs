namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>登录账号及其可进入的团队。预留标识用于签发订阅，不代表已创建团队。</summary>
public sealed record CloudProfile(string? UserName, Guid AccountId, Guid ReservedTeamId,
    TeamWorkspaceEntry[] Teams, TeamSubscriptionStatus? Subscription, bool OwnsTeam, string? SubscriptionMessage, bool CanManageSubscriptions = false);
