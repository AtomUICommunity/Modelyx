using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Workbench.Themes;
using Modeling.Workbench.Localization;
using Modeling.Database.Dialects;

namespace Modeling.Workbench.ViewModels;

/// <summary>外观选择只影响工作台，和团队连接、建模文档及撤销历史无关。</summary>
public sealed partial class ModelWorkspaceViewModel
{
    private Action<string>? _saveAppearance;

    /// <summary>首次引导与设置复用同一预览面板。</summary>
    [ObservableProperty] private bool _isAppearanceOpen;

    /// <summary>只在用户确认后标记本次引导完成。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AppearanceTitle), nameof(AppearanceAction))]
    private bool _isFirstRun;

    /// <summary>首次启动展示欢迎语，日后通过设置进入。</summary>
    public string AppearanceTitle => UiText.Get(IsFirstRun ? "Welcome" : "AppearanceSettings");

    /// <summary>可直接接受当前预选的风格。</summary>
    public string AppearanceAction => UiText.Get(IsFirstRun ? "GetStarted" : "FinishSettings");

    /// <summary>以各自语言列出可选的界面语言。</summary>
    public IReadOnlyList<string> LanguageNames => UiText.Names;

    /// <summary>切换时仅刷新界面，确认外观时保存。</summary>
    public int LanguageIndex
    {
        get => UiText.Current.Index;
        set
        {
            if ((uint)value >= LanguageNames.Count || value == LanguageIndex) return;
            UiText.Current.Select(value);
            Ai.RefreshLanguage();
            Team.RefreshLanguage();
            Updates.RefreshLanguage();
            foreach (var document in Documents) document.RefreshLocalizedStatus();
            OnPropertyChanged();
            OnPropertyChanged(nameof(AppearanceTitle));
            OnPropertyChanged(nameof(AppearanceAction));
        }
    }

    /// <summary>选择项立即驱动已有的跨页签主题同步，忽略列表重建时的空选项。</summary>
    public WorkbenchThemePalette? PreviewTheme
    {
        get => ActiveDocument?.SelectedTheme;
        set
        {
            if (value is null || ActiveDocument is not { } doc || doc.SelectedTheme == value) return;
            doc.SelectedTheme = value;
            OnPropertyChanged();
        }
    }

    /// <summary>全局代码唯一开关；默认开启，开启时禁止直接新建或改成重复代码，只能通过复用引入。</summary>
    [ObservableProperty] private bool _enforceUniqueCodes = true;

    /// <summary>响应全局代码唯一开关变更，立即同步打开文档状态并落盘保存。</summary>
    /// <param name="value">切换后的开关值。</param>
    partial void OnEnforceUniqueCodesChanged(bool value)
    {
        foreach (var document in Documents)
        {
            document.NotifyUniqueCodePreferenceChanged();
        }
        if (!_initializingPreferences)
        {
            SavePreferences();
        }
    }

    private bool _initializingPreferences;

    /// <summary>切换全局代码唯一策略并在状态栏给出即时反馈。</summary>
    [RelayCommand]
    private void ToggleEnforceUniqueCodes()
    {
        EnforceUniqueCodes = !EnforceUniqueCodes;
        if (ActiveDocument is { } doc)
        {
            doc.StatusMessage = EnforceUniqueCodes
                ? "已开启全局代码唯一：重复代码需通过复用方式引入。"
                : "已关闭全局代码唯一：允许直接录入重复代码。";
        }
    }

    /// <summary>宿主提供独立的本机用户或浏览器站点存储，读取失败仍能进入本地工作台。</summary>
    public void InitializeAppearance(Func<string?> read, Action<string> save)
    {
        _saveAppearance = save;
        AppearancePreference? preference = null;
        try
        {
            if (read() is { } json) preference = JsonSerializer.Deserialize(json, PreferenceJsonContext.Default.AppearancePreference);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // 个人设置损坏时允许重新选择，不影响工程加载。
        }
        _initializingPreferences = true;
        try
        {
            LanguageIndex = UiText.IndexOf(preference?.Language);
            if (Enum.TryParse<WorkbenchThemeKind>(preference?.Theme, out var kind) && Enum.IsDefined(kind))
                PreviewTheme = WorkbenchThemeCatalog.Get(kind);
            SqlPreviewFormat = preference?.SqlPreviewFormat ?? new();
            // 1.0.4 的偏好会自动写入 IncludeDbo=true，当时菜单没有此开关，升级后应使用新的默认值。
            if (preference?.HasDboOption != true) SqlPreviewFormat.IncludeDbo = false;
            // 未显式保存过该字段的旧配置文件默认开启全局代码唯一。
            EnforceUniqueCodes = preference?.HasUniqueCodeOption == true ? preference.EnforceUniqueCodes : true;
            IsFirstRun = IsAppearanceOpen = preference?.Completed != true;
        }
        finally
        {
            _initializingPreferences = false;
        }
    }

    /// <summary>从设置或速搜进入相同面板。</summary>
    [RelayCommand]
    private void ShowAppearance()
    {
        OnPropertyChanged(nameof(PreviewTheme));
        IsAppearanceOpen = true;
    }

    /// <summary>存储不可用时仅保留本次选择，不阻断个人使用。</summary>
    [RelayCommand]
    private void FinishAppearance()
    {
        IsFirstRun = IsAppearanceOpen = false;
        SavePreferences();
    }

    [ObservableProperty] private SqlServerScriptOptions _sqlPreviewFormat = new();

    [RelayCommand]
    private void ToggleSqlPreviewOption(string option)
    {
        var format = SqlPreviewFormat.Copy();
        switch (option)
        {
            case nameof(format.AlignColumns): format.AlignColumns = !format.AlignColumns; break;
            case nameof(format.LowerCase): format.LowerCase = !format.LowerCase; break;
            case nameof(format.BatchSeparator): format.BatchSeparator = !format.BatchSeparator; break;
            case nameof(format.IncludeDbo): format.IncludeDbo = !format.IncludeDbo; break;
            case nameof(format.TableComments): format.TableComments = !format.TableComments; break;
            case nameof(format.ColumnComments): format.ColumnComments = !format.ColumnComments; break;
            case nameof(format.IncludeIndexes): format.IncludeIndexes = !format.IncludeIndexes; break;
            default: return;
        }
        SqlPreviewFormat = format;
        SavePreferences();
    }

    private void SavePreferences()
    {
        var preference = new AppearancePreference(
            PreviewTheme?.Kind.ToString(),
            !IsFirstRun,
            SqlPreviewFormat,
            HasDboOption: true,
            Language: UiText.Current.Language,
            EnforceUniqueCodes: EnforceUniqueCodes,
            HasUniqueCodeOption: true);
        try { _saveAppearance?.Invoke(JsonSerializer.Serialize(preference, PreferenceJsonContext.Default.AppearancePreference)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (ActiveDocument is { } doc) doc.StatusMessage = "无法保存个人偏好，本次选择仍然有效。";
        }
    }
}
