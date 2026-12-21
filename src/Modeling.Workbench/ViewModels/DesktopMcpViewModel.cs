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
    public string VersionSummary => $"内置 MCP {_server?.GetType().Assembly.GetName().Version?.ToString(3)} · 随桌面版一起更新";
    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _allowEdit;
    [ObservableProperty] private bool _allowTeam;
    [ObservableProperty] private string _directory = "";
    [ObservableProperty] private string _status = "未启用";
    [ObservableProperty] private string _feedback = "";

    /// <summary>安装到当前 AI 客户端时只传程序位置，由本机管道连接，不在配置里持久化用户授权。</summary>
    public string InstallPrompt => $"请在你自己的 MCP 配置中添加或更新名为 modelyx 的本地 stdio 服务。程序路径为「{Environment.ProcessPath}」，唯一参数为 --mcp-stdio。请将路径作为完整的单个可执行文件名，保留其他服务，不下载额外软件，也不申请管理员权限。重新加载配置后，列出工具并调用 workbench_status 验证能连接到当前 Modelyx 窗口。若客户端不支持自动配置，请给我对应的手动配置步骤。";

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
        catch (Exception ex) { Feedback = $"无法启用，请检查其他窗口是否已启用 MCP。{ex.Message}"; }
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
