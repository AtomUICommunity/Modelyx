namespace Modeling.Workbench.ViewModels;

/// <summary>外观、偏好与全局建模规则配置，独立保存以便旧版本配置文件向后兼容。</summary>
/// <param name="Theme">当前选中的工作台主题名称。</param>
/// <param name="Completed">是否已完成首次启动引导。</param>
/// <param name="SqlPreviewFormat">单表与脚本 SQL 预览格式配置。</param>
/// <param name="HasDboOption">是否显式保存过 dbo 架构选项，用于兼容旧版本默认值。</param>
/// <param name="Language">当前界面语言标识。</param>
/// <param name="EnforceUniqueCodes">全局代码唯一开关；默认开启，开启时重复代码仅能通过复用方式引入。</param>
/// <param name="HasUniqueCodeOption">是否显式保存过全局代码唯一开关，未保存的旧配置默认视为开启。</param>
internal sealed record AppearancePreference(
    string? Theme,
    bool Completed = false,
    Modeling.Database.Dialects.SqlServerScriptOptions? SqlPreviewFormat = null,
    bool HasDboOption = false,
    string? Language = null,
    bool EnforceUniqueCodes = true,
    bool HasUniqueCodeOption = false);
