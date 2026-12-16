namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>一个团队的月付、年付原价和可撤销的优惠价。未定价用空值表示，不能按免费处理。</summary>
/// <param name="Seats">包括团队管理员在内的席位数。</param>
/// <param name="CloudTerabytes">按十进制 TB 配置的托管容量。</param>
/// <param name="Monthly">按月订阅的整队价格。</param>
/// <param name="Yearly">按年订阅的整队价格，独立于月价。</param>
/// <param name="MonthlyOffer">月付优惠价，清空后恢复月价。</param>
/// <param name="YearlyOffer">年付优惠价，清空后恢复年价。</param>
public sealed record SubscriptionTier(int Seats, decimal CloudTerabytes, decimal? Monthly = null, decimal? Yearly = null,
    decimal? MonthlyOffer = null, decimal? YearlyOffer = null)
{
    /// <summary>换算为签名授权使用的整数总字节数，已有授权不引用当前报价。</summary>
    public long CloudBytes => checked((long)(CloudTerabytes * 1_000_000_000_000m));
}
