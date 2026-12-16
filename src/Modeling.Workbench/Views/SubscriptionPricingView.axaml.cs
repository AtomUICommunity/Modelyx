using Avalonia.Controls;

namespace Modeling.Workbench.Views;

/// <summary>托管套餐报价与后台订阅管理的共享视图。</summary>
public sealed partial class SubscriptionPricingView : UserControl
{
    /// <summary>加载声明式布局，所有命令由团队工作区提供。</summary>
    public SubscriptionPricingView() => InitializeComponent();
}
