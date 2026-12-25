using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Workbench.Services;

namespace Modeling.Workbench.ViewModels;

/// <summary>服务默认关闭。每次启用分别授予模型修改和团队权限，安装文字不含任何凭据。</summary>
public sealed partial class DesktopMcpViewModel(ModelWorkspaceViewModel workspace) : ObservableObject
{
    private IDesktopMcpServer? _server;
    private IWorkbenchPlatformService? _platform;
    private Func<Task<string?>>? _pick;
    private int _generation;

    public bool IsAvailable => _server is not null;

    /// <summary>显示当前窗口加载的 MCP 程序集版本，便于更新后与 AI 客户端核对。</summary>
    public string VersionSummary => Localization.UiText.Format("McpVersion", _server?.GetType().Assembly.GetName().Version?.ToString(3));
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _allowEdit;
    [ObservableProperty] private bool _allowTeam;
    [ObservableProperty] private string _directory = "";
    [ObservableProperty] private string _status = "未启用";
    [ObservableProperty] private string _feedback = "";

    /// <summary>安装到当前 AI 客户端时只传程序位置，由本机管道连接，不在配置里持久化用户授权。</summary>
    public string InstallPrompt => Localization.UiText.Format("McpPrompt", Environment.ProcessPath);

    /// <summary>刷新带有程序路径及版本的本地化文本。</summary>
    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(InstallPrompt));
        OnPropertyChanged(nameof(VersionSummary));
    }

    /// <summary>由桌面宿主注入文件夹选择器和剪贴板。</summary>
    public void Attach(IDesktopMcpServer server, IWorkbenchPlatformService platform, Func<Task<string?>> pick)
    {
        (_server, _platform, _pick) = (server, platform, pick);
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(VersionSummary));
    }

    [RelayCommand] private void Show() => IsOpen = IsAvailable;
    [RelayCommand] private void Close() => IsOpen = false;

    [RelayCommand]
    private async Task PickAsync()
    {
        if (!IsRunning && _pick is not null && await _pick() is { } root) Directory = root;
    }

    [RelayCommand]
    private void Start()
    {
        if (_server is null || IsRunning) return;
        Feedback = "";
        if (!System.IO.Directory.Exists(Directory)) { Feedback = "请先选择一个已有的模型目录。"; return; }
        try
        {
            int id = ++_generation;
            _server.Start(workspace, Directory, AllowEdit, AllowTeam,
                message => { if (id == _generation) Status = message; });
            IsRunning = true;
            Status = "已启用 · 等待 AI 连接";
        }
        catch (Exception ex) { Feedback = Localization.UiText.Format("McpFailed", ex.Message); }
    }

    [RelayCommand]
    private void Stop()
    {
        _generation++;
        _server?.Stop();
        IsRunning = AllowTeam = AllowEdit = false;
        Status = "未启用";
        Feedback = "";
    }

    [RelayCommand]
    private async Task CopyAsync()
    {
        Feedback = _platform is not null && await _platform.CopyToClipboardAsync(InstallPrompt)
            ? "已复制。请粘贴给支持 MCP 的 AI 客户端。" : "复制失败，请手动选择提示词。";
    }
}
