namespace Modeling.Workbench.ViewModels;

/// <summary>外观与引导完成状态独立保存，未包含完成标记的旧主题也能预选。</summary>
internal sealed record AppearancePreference(string? Theme, bool Completed = false,
    Modeling.Database.Dialects.SqlServerScriptOptions? SqlPreviewFormat = null, bool HasDboOption = false, string? Language = null);
