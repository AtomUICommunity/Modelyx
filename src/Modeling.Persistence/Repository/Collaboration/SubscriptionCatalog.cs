namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>由服务端统一发布的整张套餐表。修改时提交读取到的版本，避免覆盖并发更新。</summary>
public sealed record SubscriptionCatalog(long Version, string Currency, SubscriptionTier[] Tiers);
