namespace Modeling.Workbench.Themes;

/// <summary>
/// 表示 Modelyx 工作台支持的可实时热切换视觉主题类别（默认采用风格 C 经典精密 CAD 工业蓝灰风）。
/// </summary>
public enum WorkbenchThemeKind
{
    /// <summary>
    /// 经典精密 CAD 蓝灰风（风格 C，默认主题：高密度制图网格、钢蓝标题栏与锐利 2px 工程卡片）。
    /// </summary>
    ClassicCad = 0,

    /// <summary>
    /// 现代浅色工程风（Ant Design Pro Daylight：清爽点阵画布与科技蓝强调色）。
    /// </summary>
    DaylightPro = 1,

    /// <summary>
    /// 深空暗夜 IDE 风（Obsidian Dark：低眩光深炭底色、电光蓝高亮与护眼高对比表卡片）。
    /// </summary>
    ObsidianDark = 2,

    /// <summary>
    /// 高对比度无障碍主题（纯黑画布、高亮度边框与金色焦点强调）。
    /// </summary>
    HighContrast = 3
}
