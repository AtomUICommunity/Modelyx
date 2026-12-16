using Avalonia.Media;

namespace Modeling.Workbench.Themes;

/// <summary>
/// 定义单个工作台主题的完整语义色板，同时驱动声明式 AXAML 界面骨架与高 DPI 画布渲染引擎。
/// </summary>
public sealed class WorkbenchThemePalette
{
    /// <summary>
    /// 初始化工作台主题语义色板实例。
    /// </summary>
    public WorkbenchThemePalette(
        WorkbenchThemeKind kind,
        string displayName,
        string description,
        bool isDark,
        bool useDraftingGridLines,
        double cardCornerRadius,
        string swatchHex,
        string headerBgHex,
        string headerFgHex,
        string toolbarBgHex,
        string subBarBgHex,
        string panelBgHex,
        string borderHex,
        string accentHex,
        string accentSoftHex,
        string statusBarBgHex,
        string statusBarFgHex,
        string primaryTextHex,
        string secondaryTextHex,
        string tabStripBgHex,
        string tabActiveBgHex,
        string sectionHeaderBgHex,
        string buttonBgHex,
        string canvasBgHex,
        string gridMinorHex,
        string gridMajorHex,
        string tableBgHex,
        string tableRowAltHex,
        string tableHeaderBgHex,
        string tableHeaderFgHex,
        string tableBorderHex,
        string tableTextHex,
        string tableMutedTextHex,
        string selectionHex,
        string hoverHex,
        string edgeHex,
        string edgeCompositeHex,
        string pkBadgeHex,
        string fkBadgeHex,
        string hudBgHex)
    {
        Kind = kind;
        DisplayName = displayName;
        Description = description;
        IsDark = isDark;
        UseDraftingGridLines = useDraftingGridLines;
        CardCornerRadius = cardCornerRadius;

        SwatchBrush = Brush(swatchHex);
        HeaderBgBrush = Brush(headerBgHex);
        HeaderFgBrush = Brush(headerFgHex);
        ToolbarBgBrush = Brush(toolbarBgHex);
        SubBarBgBrush = Brush(subBarBgHex);
        PanelBgBrush = Brush(panelBgHex);
        BorderBrush = Brush(borderHex);
        AccentBrush = Brush(accentHex);
        AccentSoftBrush = Brush(accentSoftHex);
        StatusBarBgBrush = Brush(statusBarBgHex);
        StatusBarFgBrush = Brush(statusBarFgHex);
        PrimaryTextBrush = Brush(primaryTextHex);
        SecondaryTextBrush = Brush(secondaryTextHex);
        TabStripBgBrush = Brush(tabStripBgHex);
        TabActiveBgBrush = Brush(tabActiveBgHex);
        SectionHeaderBgBrush = Brush(sectionHeaderBgHex);
        ButtonBgBrush = Brush(buttonBgHex);
        HudBgBrush = Brush(hudBgHex);

        CanvasBgColor = Color.Parse(canvasBgHex);
        GridMinorColor = Color.Parse(gridMinorHex);
        GridMajorColor = Color.Parse(gridMajorHex);
        TableBgColor = Color.Parse(tableBgHex);
        TableRowAltColor = Color.Parse(tableRowAltHex);
        TableHeaderBgColor = Color.Parse(tableHeaderBgHex);
        TableHeaderFgColor = Color.Parse(tableHeaderFgHex);
        TableBorderColor = Color.Parse(tableBorderHex);
        TableTextColor = Color.Parse(tableTextHex);
        TableMutedTextColor = Color.Parse(tableMutedTextHex);
        SelectionColor = Color.Parse(selectionHex);
        HoverColor = Color.Parse(hoverHex);
        EdgeColor = Color.Parse(edgeHex);
        EdgeCompositeColor = Color.Parse(edgeCompositeHex);
        PkBadgeColor = Color.Parse(pkBadgeHex);
        FkBadgeColor = Color.Parse(fkBadgeHex);
    }

    /// <summary>获取主题类型标识。</summary>
    public WorkbenchThemeKind Kind { get; }

    /// <summary>获取主题中文显示名称。</summary>
    public string DisplayName { get; }

    /// <summary>获取主题设计说明。</summary>
    public string Description { get; }

    /// <summary>获取该主题是否属于暗色模式（联动 Avalonia ThemeVariant 与 AtomUI 暗色变体）。</summary>
    public bool IsDark { get; }

    /// <summary>Fluent 控件以当前色板选择明暗资源，不依赖全局 AtomUI 异步切换顺序。</summary>
    public Avalonia.Styling.ThemeVariant Variant => IsDark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;

    /// <summary>主操作按钮使用成对的底色和文字，包含高对比主题的金底黑字。</summary>
    public IBrush ActionBackground => Kind switch
    {
        WorkbenchThemeKind.HighContrast => AccentBrush,
        WorkbenchThemeKind.ObsidianDark => Brush("#93C5FD"),
        WorkbenchThemeKind.DaylightPro => Brush("#1456B8"),
        _ => AccentBrush
    };

    /// <summary>与主操作背景配对，避免浅色文字落在亮色按钮上。</summary>
    public IBrush ActionForeground => IsDark ? Brush("#080C12") : Brushes.White;

    /// <summary>获取画布是否使用 CAD 精密主/次十字制图网格线（为假时采用现代点阵）。</summary>
    public bool UseDraftingGridLines { get; }

    /// <summary>获取物理表卡片圆角半径（风格 C 为 2px 锐利工程风，现代风为 6px）。</summary>
    public double CardCornerRadius { get; }

    /// <summary>获取主题色卡预览圆点画刷。</summary>
    public IBrush SwatchBrush { get; }

    /// <summary>获取侧栏、工具箱与输出栏 CAD 标题条背景画刷。</summary>
    public IBrush HeaderBgBrush { get; }

    /// <summary>获取侧栏、工具箱与输出栏 CAD 标题条前景画刷。</summary>
    public IBrush HeaderFgBrush { get; }

    /// <summary>获取顶部主菜单与工具栏背景画刷。</summary>
    public IBrush ToolbarBgBrush { get; }

    /// <summary>获取次级操作条与提示条背景画刷。</summary>
    public IBrush SubBarBgBrush { get; }

    /// <summary>获取左右停靠面板与底部抽屉背景画刷。</summary>
    public IBrush PanelBgBrush { get; }

    /// <summary>获取统一面板与 CAD 线框描边画刷。</summary>
    public IBrush BorderBrush { get; }

    /// <summary>获取主题强调色画刷。</summary>
    public IBrush AccentBrush { get; }

    /// <summary>获取主题强调浅底画刷。</summary>
    public IBrush AccentSoftBrush { get; }

    /// <summary>获取底部状态栏背景画刷。</summary>
    public IBrush StatusBarBgBrush { get; }

    /// <summary>获取底部状态栏前景画刷。</summary>
    public IBrush StatusBarFgBrush { get; }

    /// <summary>获取工作台主文字前景画刷（保障明暗主题下菜单、标签与按钮高对比可读）。</summary>
    public IBrush PrimaryTextBrush { get; }

    /// <summary>获取工作台次级辅助文字前景画刷。</summary>
    public IBrush SecondaryTextBrush { get; }

    /// <summary>获取顶部文档/图纸标签条背景画刷。</summary>
    public IBrush TabStripBgBrush { get; }

    /// <summary>获取活动文档/图纸标签背景画刷。</summary>
    public IBrush TabActiveBgBrush { get; }

    /// <summary>获取工具箱折叠分组标题条背景画刷。</summary>
    public IBrush SectionHeaderBgBrush { get; }

    /// <summary>获取工具栏与 HUD 按钮常规底色画刷。</summary>
    public IBrush ButtonBgBrush { get; }

    /// <summary>获取画布悬浮 HUD 控制条半透明背景画刷。</summary>
    public IBrush HudBgBrush { get; }

    /// <summary>获取画布底色。</summary>
    public Color CanvasBgColor { get; }

    /// <summary>获取画布细网格线/点阵颜色。</summary>
    public Color GridMinorColor { get; }

    /// <summary>获取画布主网格线颜色（每 5 格加粗一次）。</summary>
    public Color GridMajorColor { get; }

    /// <summary>获取物理表卡片主体底色。</summary>
    public Color TableBgColor { get; }

    /// <summary>获取物理表奇偶列交替斑马纹底色。</summary>
    public Color TableRowAltColor { get; }

    /// <summary>获取物理表卡片表头底色。</summary>
    public Color TableHeaderBgColor { get; }

    /// <summary>获取物理表卡片表头文字色。</summary>
    public Color TableHeaderFgColor { get; }

    /// <summary>获取物理表卡片常规边框色。</summary>
    public Color TableBorderColor { get; }

    /// <summary>获取物理表列名主文字色。</summary>
    public Color TableTextColor { get; }

    /// <summary>获取物理表数据类型辅助文字色。</summary>
    public Color TableMutedTextColor { get; }

    /// <summary>获取选中图元强调边框与外发光色。</summary>
    public Color SelectionColor { get; }

    /// <summary>获取悬停图元与关联外键高亮色。</summary>
    public Color HoverColor { get; }

    /// <summary>获取常规外键连线颜色。</summary>
    public Color EdgeColor { get; }

    /// <summary>获取复合外键连线颜色。</summary>
    public Color EdgeCompositeColor { get; }

    /// <summary>获取主键 PK 金色钥匙/徽章颜色。</summary>
    public Color PkBadgeColor { get; }

    /// <summary>获取外键 FK 徽章颜色。</summary>
    public Color FkBadgeColor { get; }

    /// <summary>从十六进制色值构造不可变单色画刷。</summary>
    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
