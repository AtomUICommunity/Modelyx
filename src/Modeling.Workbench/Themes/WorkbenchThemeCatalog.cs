namespace Modeling.Workbench.Themes;

/// <summary>
/// 提供 Modelyx 内置的 4 套完整工作台主题配置目录（默认风格 C 经典精密 CAD 蓝灰风，支持实时切换）。
/// </summary>
public static class WorkbenchThemeCatalog
{
    /// <summary>
    /// 风格 C 默认主题：经典精密 CAD 工业蓝灰风（高密度工程制图网格、冷钢蓝灰标题条、2px 锐利表卡片与金色主键图标）。
    /// </summary>
    public static WorkbenchThemePalette ClassicCad { get; } = new(
        kind: WorkbenchThemeKind.ClassicCad,
        displayName: "经典精密 CAD",
        description: "经典工程制图风：精密主次网格、冷钢蓝灰骨架与 2px 锐利实体卡片。",
        isDark: false,
        useDraftingGridLines: true,
        cardCornerRadius: 2.0,
        swatchHex: "#2B4C72",
        headerBgHex: "#DCE5F0",
        headerFgHex: "#1A334D",
        toolbarBgHex: "#EAF0F7",
        subBarBgHex: "#E2EAF3",
        panelBgHex: "#F7F9FC",
        borderHex: "#B5C5D8",
        accentHex: "#2B579A",
        accentSoftHex: "#D6E4F5",
        statusBarBgHex: "#254363",
        statusBarFgHex: "#F1F5F9",
        primaryTextHex: "#1A2736",
        secondaryTextHex: "#4E657E",
        tabStripBgHex: "#D7E1ED",
        tabActiveBgHex: "#FFFFFF",
        sectionHeaderBgHex: "#E1E9F2",
        buttonBgHex: "#F2F6FB",
        canvasBgHex: "#F2F5F9",
        gridMinorHex: "#E3EAF2",
        gridMajorHex: "#CBD7E5",
        tableBgHex: "#FFFFFF",
        tableRowAltHex: "#F7FAFD",
        tableHeaderBgHex: "#CDDCED",
        tableHeaderFgHex: "#142A42",
        tableBorderHex: "#2E4D6E",
        tableTextHex: "#1A2533",
        tableMutedTextHex: "#49607A",
        selectionHex: "#1D4ED8",
        hoverHex: "#0284C7",
        edgeHex: "#2C4968",
        edgeCompositeHex: "#B45309",
        pkBadgeHex: "#D97706",
        fkBadgeHex: "#2563EB",
        hudBgHex: "#F2FFFFFF");

    /// <summary>
    /// 现代浅色工程风（Ant Design Pro Daylight）。
    /// </summary>
    public static WorkbenchThemePalette DaylightPro { get; } = new(
        kind: WorkbenchThemeKind.DaylightPro,
        displayName: "现代浅色 Pro",
        description: "Ant Design 现代浅色工程风：清爽点阵画布、纯白轻阴影卡片与科技蓝强调色。",
        isDark: false,
        useDraftingGridLines: false,
        cardCornerRadius: 6.0,
        swatchHex: "#1677FF",
        headerBgHex: "#F0F5FF",
        headerFgHex: "#1D39C4",
        toolbarBgHex: "#FFFFFF",
        subBarBgHex: "#F8FAFC",
        panelBgHex: "#FFFFFF",
        borderHex: "#E2E8F0",
        accentHex: "#1677FF",
        accentSoftHex: "#E6F4FF",
        statusBarBgHex: "#F1F5F9",
        statusBarFgHex: "#334155",
        primaryTextHex: "#1E293B",
        secondaryTextHex: "#64748B",
        tabStripBgHex: "#EFF3F8",
        tabActiveBgHex: "#FFFFFF",
        sectionHeaderBgHex: "#F1F5F9",
        buttonBgHex: "#FFFFFF",
        canvasBgHex: "#F5F7FA",
        gridMinorHex: "#D1D9E6",
        gridMajorHex: "#BAC6D8",
        tableBgHex: "#FFFFFF",
        tableRowAltHex: "#FAFBFD",
        tableHeaderBgHex: "#E6F4FF",
        tableHeaderFgHex: "#0958D9",
        tableBorderHex: "#93C5FD",
        tableTextHex: "#1F2937",
        tableMutedTextHex: "#6B7280",
        selectionHex: "#1677FF",
        hoverHex: "#0EA5E9",
        edgeHex: "#475569",
        edgeCompositeHex: "#EA580C",
        pkBadgeHex: "#F59E0B",
        fkBadgeHex: "#1677FF",
        hudBgHex: "#F2FFFFFF");

    /// <summary>
    /// 深空暗夜 IDE 风（Obsidian Dark）。
    /// </summary>
    public static WorkbenchThemePalette ObsidianDark { get; } = new(
        kind: WorkbenchThemeKind.ObsidianDark,
        displayName: "深空暗夜 IDE",
        description: "低眩光深空研发 IDE 风格：深炭画布、石墨侧栏、电光蓝焦点强调与护眼暗夜表卡片。",
        isDark: true,
        useDraftingGridLines: true,
        cardCornerRadius: 4.0,
        swatchHex: "#3B82F6",
        headerBgHex: "#1E293B",
        headerFgHex: "#E2E8F0",
        toolbarBgHex: "#161B22",
        subBarBgHex: "#121720",
        panelBgHex: "#161B22",
        borderHex: "#2C3748",
        accentHex: "#3B82F6",
        accentSoftHex: "#1D3557",
        statusBarBgHex: "#0F172A",
        statusBarFgHex: "#E2E8F0",
        primaryTextHex: "#E6EDF3",
        secondaryTextHex: "#94A3B8",
        tabStripBgHex: "#0F141B",
        tabActiveBgHex: "#1E2634",
        sectionHeaderBgHex: "#1D2432",
        buttonBgHex: "#212936",
        canvasBgHex: "#0D1117",
        gridMinorHex: "#161F2D",
        gridMajorHex: "#233146",
        tableBgHex: "#161B22",
        tableRowAltHex: "#1B222D",
        tableHeaderBgHex: "#1E2E46",
        tableHeaderFgHex: "#E6EDF3",
        tableBorderHex: "#3E526E",
        tableTextHex: "#E6EDF3",
        tableMutedTextHex: "#8B949E",
        selectionHex: "#60A5FA",
        hoverHex: "#38BDF8",
        edgeHex: "#7C93B0",
        edgeCompositeHex: "#F59E0B",
        pkBadgeHex: "#FBBF24",
        fkBadgeHex: "#60A5FA",
        hudBgHex: "#EB161B22");

    /// <summary>
    /// 高对比度无障碍主题（High Contrast）。
    /// </summary>
    public static WorkbenchThemePalette HighContrast { get; } = new(
        kind: WorkbenchThemeKind.HighContrast,
        displayName: "高对比度",
        description: "极致清晰高对比度主题：纯黑底色、高可见度白边与金青双色焦点提示。",
        isDark: true,
        useDraftingGridLines: true,
        cardCornerRadius: 2.0,
        swatchHex: "#FFD700",
        headerBgHex: "#141414",
        headerFgHex: "#FFD700",
        toolbarBgHex: "#0A0A0A",
        subBarBgHex: "#121212",
        panelBgHex: "#080808",
        borderHex: "#FFFFFF",
        accentHex: "#FFD700",
        accentSoftHex: "#292500",
        statusBarBgHex: "#000000",
        statusBarFgHex: "#FFD700",
        primaryTextHex: "#FFFFFF",
        secondaryTextHex: "#D1D5DB",
        tabStripBgHex: "#000000",
        tabActiveBgHex: "#1C1C1C",
        sectionHeaderBgHex: "#1A1A1A",
        buttonBgHex: "#181818",
        canvasBgHex: "#000000",
        gridMinorHex: "#1C1C1C",
        gridMajorHex: "#383838",
        tableBgHex: "#0B0B0B",
        tableRowAltHex: "#141414",
        tableHeaderBgHex: "#1C1C1C",
        tableHeaderFgHex: "#FFD700",
        tableBorderHex: "#FFFFFF",
        tableTextHex: "#FFFFFF",
        tableMutedTextHex: "#D1D5DB",
        selectionHex: "#00E5FF",
        hoverHex: "#FFD700",
        edgeHex: "#E5E7EB",
        edgeCompositeHex: "#FFD700",
        pkBadgeHex: "#FFD700",
        fkBadgeHex: "#00E5FF",
        hudBgHex: "#F2000000");

    /// <summary>获取全部内置主题的有序只读列表（以风格 C 为首项默认推荐）。</summary>
    public static IReadOnlyList<WorkbenchThemePalette> All { get; } =
    [
        ClassicCad,
        DaylightPro,
        ObsidianDark,
        HighContrast
    ];

    /// <summary>按主题枚举类型获取对应的语义色板。</summary>
    /// <param name="kind">主题类型枚举。</param>
    /// <returns>匹配的主题色板，未识别时回退至默认风格 C。</returns>
    public static WorkbenchThemePalette Get(WorkbenchThemeKind kind) => kind switch
    {
        WorkbenchThemeKind.DaylightPro => DaylightPro,
        WorkbenchThemeKind.ObsidianDark => ObsidianDark,
        WorkbenchThemeKind.HighContrast => HighContrast,
        _ => ClassicCad
    };
}
