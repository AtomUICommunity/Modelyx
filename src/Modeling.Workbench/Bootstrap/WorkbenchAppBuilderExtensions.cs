using AtomUI;
using AtomUI.DesignLanguages.AntDesign;
using AtomUI.Desktop.Controls;
using AtomUI.Desktop.Controls.Themes.AntDesign;
using AtomUI.Fonts.AlibabaPuHuiTi;
using AtomUI.Fonts.AlibabaSans;
using AtomUI.Localization;
using Avalonia;
using Avalonia.Media;

namespace Modeling.Workbench.Bootstrap;

/// <summary>
/// 提供跨桌面端与 WebAssembly 浏览器端共享的 AtomUI Ant Design 初始化扩展方法，确保全平台外观与语言一致。
/// </summary>
public static class WorkbenchAppBuilderExtensions
{
    /// <summary>
    /// 为 <see cref="AppBuilder"/> 装配 AtomUI 6.3 核心服务、Ant Design 拂晓蓝主题、桌面控件包及阿里巴巴普惠字体。
    /// </summary>
    /// <param name="appBuilder">Avalonia 应用构建器。</param>
    /// <returns>已完成 AtomUI 装配的构建器实例。</returns>
    public static AppBuilder ConfigureAtomUIWorkbench(this AppBuilder appBuilder)
    {
        ArgumentNullException.ThrowIfNull(appBuilder);

        string chineseFamily = AlibabaPuHuiTiFontConstants.FontFamily;
        string defaultFamily = $"fonts:AlibabaSans#Alibaba Sans, {chineseFamily}, $Default";
        return appBuilder
            .WithAlibabaSansFont()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = defaultFamily,
                FontFallbacks = [new FontFallback { FontFamily = FontFamily.Parse(chineseFamily) }]
            })
            .UseAtomUI(builder =>
            {
                builder.UseLanguages(LanguageTags.ZhCN, [LanguageTags.ZhCN, LanguageTags.EnUS]);
                builder.UseAlibabaSansFont();
                builder.UseAlibabaPuHuiTiFont();
                // WASM 无法依赖系统中文字体；共享字体栈同时供 AtomUI 控件和 Avalonia 画布使用。
                builder.WithDefaultFontFamily(FontFamily.Parse(defaultFamily));
                // AddDesktopControls 注册主题值，控件包本身需要由共享启动链显式启用。
                builder.UseDesktopControls();
                builder.UseAntDesign(ant =>
                {
                    ant.WithDefaultTheme(AntDesignThemes.DaybreakBlue);
                    ant.AddDesktopControls();
                });
            });
    }
}
