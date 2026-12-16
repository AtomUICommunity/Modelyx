using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Persistence.Repository.Collaboration;

namespace Modeling.Workbench.ViewModels;

/// <summary>在文本框中保留编辑中的原始输入，避免将非法金额静默替换成旧值或零。</summary>
public sealed partial class SubscriptionTierViewModel(SubscriptionTier tier, string currency) : ObservableObject
{
    /// <summary>含管理员的席位数。</summary>
    [ObservableProperty] private string _seats = tier.Seats.ToString(CultureInfo.InvariantCulture);

    /// <summary>按十进制 TB 配置云空间。</summary>
    [ObservableProperty] private string _space = tier.CloudTerabytes.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>月付原价。</summary>
    [ObservableProperty] private string _monthly = Display(tier.Monthly);

    /// <summary>月付优惠价。</summary>
    [ObservableProperty] private string _monthlyOffer = Display(tier.MonthlyOffer);

    /// <summary>年付原价。</summary>
    [ObservableProperty] private string _yearly = Display(tier.Yearly);

    /// <summary>年付优惠价。</summary>
    [ObservableProperty] private string _yearlyOffer = Display(tier.YearlyOffer);

    /// <summary>普通账号所见的已发布月付报价。</summary>
    public string MonthlyLabel { get; } = PriceLabel(tier.Monthly, tier.MonthlyOffer, currency);

    /// <summary>普通账号所见的已发布年付报价。</summary>
    public string YearlyLabel { get; } = PriceLabel(tier.Yearly, tier.YearlyOffer, currency);

    /// <summary>未定价的周期不提供购买入口，优惠与原价同时展示。</summary>
    private static string PriceLabel(decimal? price, decimal? offer, string currency) =>
        price == null ? "暂未开放" : offer == null ? $"{currency} {Display(price)}"
        : $"{currency} {Display(offer)}（原价 {Display(price)}）";

    /// <summary>空白与零严格区分，金额统一使用小数点。</summary>
    private static string Display(decimal? value) => value?.ToString("0.00", CultureInfo.InvariantCulture) ?? "";

    /// <summary>提交前校验文本格式，最终档位、币种和金额规则由网关统一执行。</summary>
    internal SubscriptionTier ToTier()
    {
        if (!int.TryParse(Seats.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int seats))
            throw new InvalidOperationException("人数须为正整数。");
        return new(seats, Number(Space) ?? throw new InvalidOperationException("请填写云空间。"),
            Number(Monthly), Number(Yearly), Number(MonthlyOffer), Number(YearlyOffer));
    }

    /// <summary>拒绝千位分隔符和指数形式，留空表示不出售或取消优惠。</summary>
    private static decimal? Number(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value)
            ? value : throw new InvalidOperationException("云空间和价格请使用数字及小数点。");
    }
}
