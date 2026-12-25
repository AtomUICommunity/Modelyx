using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Workbench.Localization;
using Modeling.Workbench.Services;

namespace Modeling.Workbench.ViewModels;

/// <summary>自动启动与模型编辑分别记住上次设置，团队授权只在本轮服务有效。</summary>
public sealed partial class DesktopMcpViewModel(ModelWorkspaceViewModel workspace) : ObservableObject
{
    private IDesktopMcpServer? _server;
    private IWorkbenchPlatformService? _platform;
    private string? _startupMarker;
    private string? _editMarker;
    private int _generation;
    private int _connections;

    /// <summary>仅由桌面宿主注入管道服务后显示 MCP 入口。</summary>
    public bool IsAvailable => _server is not null;

    /// <summary>显示当前窗口加载的 MCP 程序集版本，便于更新后与 AI 客户端核对。</summary>
    public string VersionSummary => Localization.UiText.Format("McpVersion", _server?.GetType().Assembly.GetName().Version?.ToString(3));
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Status))] private bool _isRunning;
    private bool _allowEdit;
    [ObservableProperty] private bool _allowTeam;
    [ObservableProperty] private string _feedback = "";
    private bool _autoStart;

    /// <summary>是否在工作台打开时自动启动服务，默认关闭。</summary>
    public bool AutoStart
    {
        get => _autoStart;
        set => SaveSwitch(ref _autoStart, value, _startupMarker);
    }

    /// <summary>编辑授权随本机用户设置保留，已连接的客户端使用本轮启动时的权限。</summary>
    public bool AllowEdit
    {
        get => _allowEdit;
        set => SaveSwitch(ref _allowEdit, value, _editMarker);
    }

    /// <summary>每个选项使用独立标记。先保存再更新界面，保存失败时保留原值并提示用户。</summary>
    private void SaveSwitch(ref bool field, bool value, string? marker,
        [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
    {
        if (value == field || marker is null) return;
        try
        {
            if (value)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
                File.WriteAllText(marker, "");
            }
            else File.Delete(marker);
            SetProperty(ref field, value, property);
            Feedback = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Feedback = UiText.Get("McpSettingsFailed");
            OnPropertyChanged(property);
        }
    }

    /// <summary>显示本窗口当前的客户端数量，断开最后一个连接后恢复等待状态。</summary>
    public string Status => !IsRunning ? UiText.Get("McpDisabled") : _connections == 0
        ? UiText.Get("McpWaiting") : UiText.Format("McpConnected", _connections);

    /// <summary>只在本机面板显示当前目录，尚未保存时仍然允许操作工作台内存模型。</summary>
    public string DirectorySummary => workspace.ActiveDocument?.GetAutomationDirectory() is { } path
        ? UiText.Format("McpDirectory", path) : UiText.Get("McpNoDirectory");

    /// <summary>安装到当前 AI 客户端时只传程序位置，授权设置仅由桌面端管理。</summary>
    public string InstallPrompt => Localization.UiText.Format("McpPrompt", Environment.ProcessPath);

    /// <summary>刷新带有程序路径及版本的本地化文本。</summary>
    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(InstallPrompt));
        OnPropertyChanged(nameof(VersionSummary));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(DirectorySummary));
    }

    /// <summary>由桌面窗口注入监听器、剪贴板与个人设置目录，初始化过程中不写入配置。</summary>
    public void Attach(IDesktopMcpServer server, IWorkbenchPlatformService platform, string settings)
    {
        (_server, _platform) = (server, platform);
        _startupMarker = Path.Combine(settings, "mcp.autostart");
        _editMarker = Path.Combine(settings, "mcp.edit");
        _autoStart = File.Exists(_startupMarker);
        _allowEdit = File.Exists(_editMarker);
        OnPropertyChanged(nameof(AutoStart));
        OnPropertyChanged(nameof(AllowEdit));
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(VersionSummary));
    }

    /// <summary>窗口打开时沿用上次编辑设置，团队访问仍需本次明确授权。</summary>
    public void StartIfEnabled()
    {
        if (!AutoStart || IsRunning) return;
        AllowTeam = false;
        Start();
    }

    /// <summary>每次打开面板都重新获取活动项目，反映切换和另存为后的目录。</summary>
    [RelayCommand]
    private void Show()
    {
        OnPropertyChanged(nameof(DirectorySummary));
        IsOpen = IsAvailable;
    }

    /// <summary>关闭面板，保留服务与已连接的会话。</summary>
    [RelayCommand] private void Close() => IsOpen = false;

    /// <summary>按本轮授权启动。使用代次过滤停止前已排入 UI 队列的状态通知。</summary>
    [RelayCommand]
    private void Start()
    {
        if (_server is null || IsRunning) return;
        Feedback = "";
        try
        {
            int id = ++_generation;
            _server.Start(workspace, AllowEdit, AllowTeam, count =>
            {
                if (id != _generation) return;
                if (count is null)
                {
                    Stop();
                    Feedback = UiText.Get("McpInterrupted");
                    return;
                }
                _connections = count.Value;
                OnPropertyChanged(nameof(Status));
            });
            IsRunning = true;
        }
        catch (Exception ex) { Feedback = Localization.UiText.Format("McpFailed", ex.Message); }
    }

    /// <summary>停止全部连接并撤销本次团队授权，保留自动启动和编辑设置。</summary>
    [RelayCommand]
    private void Stop()
    {
        _generation++;
        _server?.Stop();
        _connections = 0;
        IsRunning = AllowTeam = false;
        Feedback = "";
    }

    /// <summary>将当前可执行文件的安装提示词复制到系统剪贴板，并反馈结果。</summary>
    [RelayCommand]
    private async Task CopyAsync()
    {
        Feedback = _platform is not null && await _platform.CopyToClipboardAsync(InstallPrompt)
            ? "已复制。请粘贴给支持 MCP 的 AI 客户端。" : "复制失败，请手动选择提示词。";
    }
}
