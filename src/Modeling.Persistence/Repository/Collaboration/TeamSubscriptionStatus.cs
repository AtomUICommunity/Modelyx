namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>供已登录成员查看的服务端订阅与容量摘要。</summary>
/// <param name="SeatLimit">包含管理员在内的成员上限。</param>
/// <param name="ExpiresAt">本期团队订阅到期时刻。</param>
/// <param name="UsedCloudBytes">Modelyx 托管的工程及历史字节数，客户存储时为空。</param>
/// <param name="CloudBytes">已授权的云空间总额，客户存储时为空。</param>
public sealed record TeamSubscriptionStatus(int SeatLimit, DateTimeOffset ExpiresAt, long? UsedCloudBytes, long? CloudBytes);
