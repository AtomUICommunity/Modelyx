using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Persistence.Repository.Collaboration;

namespace Modeling.Workbench.ViewModels;

/// <summary>同一账号页提供只读报价以及平台管理员专用的订阅管理。</summary>
public sealed partial class TeamWorkspaceViewModel
{
    /// <summary>仅在登录身份具备部署方授权时展示后台入口。</summary>
    public bool CanManageSubscriptions => Account?.CanManageSubscriptions == true;

    /// <summary>正在查看或维护当前站点的订阅报价。</summary>
    [ObservableProperty] private bool _isPricingOpen;

    /// <summary>编辑和只读视图互斥，每次进入都从服务器读取最新版本。</summary>
    [ObservableProperty] private bool _isEditingPricing;

    /// <summary>报价快照的版本，随保存请求传回服务器。</summary>
    [ObservableProperty] private long _pricingVersion;

    /// <summary>同一张价格表使用相同的货币。</summary>
    [ObservableProperty] private string _currency = "";

    /// <summary>当前三个档位的编辑副本，关闭时直接丢弃。</summary>
    [ObservableProperty] private IReadOnlyList<SubscriptionTierViewModel> _pricingRows = [];

    /// <summary>所有登录账号均能查看当前云套餐。</summary>
    [RelayCommand]
    private Task ViewPricingAsync() => LoadPricingAsync(false);

    /// <summary>团队管理员身份本身不提供后台权限。</summary>
    [RelayCommand]
    private Task ManagePricingAsync() => CanManageSubscriptions ? LoadPricingAsync(true) : Task.CompletedTask;

    /// <summary>拉取服务端最新快照，避免其他窗口改价后继续显示本地缓存。</summary>
    private Task LoadPricingAsync(bool edit) => RunAsync(async client =>
    {
        var catalog = await client.PricingAsync();
        SetPricing(catalog);
        IsEditingPricing = edit;
        IsPricingOpen = true;
    });

    /// <summary>使用全新的行模型，避免报价页展示未发布的编辑。</summary>
    private void SetPricing(SubscriptionCatalog catalog)
    {
        Currency = catalog.Currency;
        PricingVersion = catalog.Version;
        PricingRows = catalog.Tiers.Select(row => new SubscriptionTierViewModel(row, catalog.Currency)).ToArray();
    }

    /// <summary>保存以服务端确认为准，失败时保留编辑以便修正。</summary>
    [RelayCommand]
    private Task PublishPricingAsync() => RunAsync(async client =>
    {
        if (!CanManageSubscriptions || !IsEditingPricing) return;
        var saved = await client.PublishPricingAsync(new(PricingVersion, Currency, PricingRows.Select(row => row.ToTier()).ToArray()));
        SetPricing(saved);
        Status = $"套餐第 {saved.Version} 版已发布，已签发的本期权益保持不变。";
    });

    /// <summary>关闭后台、退出账号或切换站点时清空草稿。</summary>
    [RelayCommand]
    private void ClosePricing()
    {
        IsPricingOpen = IsEditingPricing = false;
        PricingRows = [];
        PricingVersion = 0;
        Currency = Status = "";
    }
}
