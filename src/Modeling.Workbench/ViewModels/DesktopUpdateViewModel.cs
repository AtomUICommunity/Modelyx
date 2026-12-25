using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Updates;

namespace Modeling.Workbench.ViewModels;

/// <summary>协调手动查询、服务推送与用户确认的下载。所有显示状态只在窗口线程更新。</summary>
public sealed partial class DesktopUpdateViewModel : ObservableObject
{
    private ReleaseClient? _client;
    private ReleaseInfo? _release;
    private Func<Uri, Task<bool>>? _openPage;
    private Func<string, Task<bool>>? _openFolder;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _operation;
    private string? _download;
    private Func<bool>? _canExit;
    private Action? _exit;

    /// <summary>Windows 更新由用户明确授权退出和安装。</summary>
    public string DownloadLabel => OperatingSystem.IsWindows() ? "更新并重启" : "下载更新";

    /// <summary>只有独立桌面宿主提供更新入口。</summary>
    [ObservableProperty] private bool _enabled;
    /// <summary>打开面板期间隔离工作台键盘和鼠标操作。</summary>
    [ObservableProperty] private bool _isOpen;
    /// <summary>当前任务运行期间隐藏重复提交入口。</summary>
    [ObservableProperty] private bool _busy;
    /// <summary>版本、故障或完成状态标题。</summary>
    [ObservableProperty] private string _title = "";
    /// <summary>包信息、失败原因或下一步操作。</summary>
    [ObservableProperty] private string _message = "";
    /// <summary>仅新版本且存在经过来源验证的平台包时显示。</summary>
    [ObservableProperty] private bool _canDownload;
    /// <summary>只有通过摘要校验后才允许定位下载文件。</summary>
    [ObservableProperty] private bool _saved;
    /// <summary>仅在实际传输发行包时显示进度。</summary>
    [ObservableProperty] private bool _downloading;
    /// <summary>按声明文件长度计算的下载百分比。</summary>
    [ObservableProperty] private int _percent;
    /// <summary>面板底部明确标识当前进程版本和推送配置状态。</summary>
    public string Summary => Localization.UiText.Format("CurrentVersion", _client?.Current,
        _client?.IsPreview == true ? " " + Localization.UiText.Get("PreviewVersion") : "",
        Localization.UiText.Get(_client?.InvalidServer == true ? "InvalidPush" : _client?.Subscribed == true
            ? "PushEnabled" : Environment.GetEnvironmentVariable("MODELYX_UPDATE_SERVER") == "off" ? "ManualCheck" : "StartupCheck"));

    /// <summary>刷新版本栏，保留检查和下载状态。</summary>
    internal void RefreshLanguage() => OnPropertyChanged(nameof(Summary));

    /// <summary>由独立桌面入口注入个人路径与系统浏览器、目录打开委托。</summary>
    internal void Initialize(string settings, Func<bool> canExit, Action exit, Func<Uri, Task<bool>> openPage, Func<string, Task<bool>> openFolder)
    {
        _client = new(ReleaseChannel.Desktop, settings);
        _canExit = canExit;
        _exit = exit;
        _openPage = openPage;
        _openFolder = openFolder;
        Enabled = true;
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>窗口就绪后启动单个订阅。编辑期间保留新版本，手动已看过的版本不重复弹出。</summary>
    internal Task WatchAsync(Func<bool> ready) => _client!.WatchAsync(async release =>
    {
        while (!_lifetime.IsCancellationRequested)
        {
            if (await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_lifetime.IsCancellationRequested || _release?.Version >= release.Version) return true;
                if (!ready() || IsOpen || Busy) return false;
                Present(release);
                IsOpen = true;
                return true;
            })) return;
            await Task.Delay(1000, _lifetime.Token);
        }
    }, _lifetime.Token);

    /// <summary>退出时停止订阅和下载，等待临时文件清理由下载服务负责。</summary>
    internal void Stop() => _lifetime.Cancel();

    /// <summary>每次手动进入均重新检查，忽略自动提醒的历史记录。</summary>
    [RelayCommand]
    private async Task CheckAsync()
    {
        if (_client is null || Busy) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _operation = operation;
        _release = null;
        CanDownload = Saved = false;
        Title = "正在检查更新";
        Message = "正在获取 GitHub Releases 中的稳定版本…";
        Busy = IsOpen = true;
        try
        {
            var result = await _client.CheckAsync(operation.Token);
            if (!operation.IsCancellationRequested) Present(result);
        }
        catch (Exception ex)
        {
            Title = "检查更新失败";
            Message = ReleaseClient.Describe(ex);
        }
        finally { Busy = false; _operation = null; }
    }

    /// <summary>统一处理手动和推送的结果，缺少摘要或架构不匹配时只保留发行页。</summary>
    private void Present(ReleaseInfo? release)
    {
        _release = release;
        Saved = CanDownload = false;
        if (release is null || !_client!.IsNewer(release.Version))
        {
            Title = release is null ? "暂无稳定发行" : "已是最新版本";
            Message = release is null ? "GitHub 上还没有桌面稳定版。" : Localization.UiText.Format("LatestStable", release.Version);
            return;
        }
        _client.MarkSeen(release.Version);
        Title = Localization.UiText.Format("UpdateFound", release.Version);
        if (release.Package is not { } package)
        {
            Message = "此版本暂无适合当前平台且带 SHA-256 摘要的包，请查看发布页。";
            return;
        }
        CanDownload = true;
        Message = $"{package.Name}   ·   {package.Size / 1048576d:0.##} MB\n" + Localization.UiText.Get("VerifyDownload") + " " +
            (!OperatingSystem.IsWindows() ? Localization.UiText.Get("ManualExtract") : _client.IsInstalled
                ? Localization.UiText.Get("InstalledUpdate")
                : Localization.UiText.Get("PortableUpdate"));
    }

    /// <summary>用户主动下载，失败可重试。仅在校验通过后给出实际保存位置。</summary>
    [RelayCommand]
    private async Task DownloadAsync()
    {
        if (Busy || !CanDownload || _release is null) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _operation = operation;
        if (OperatingSystem.IsWindows() && !_canExit!())
        {
            Message = "请先关闭更新面板，保存全部模型并结束编辑，再检查更新。";
            _operation = null;
            return;
        }
        Busy = Downloading = true;
        Percent = 0;
        CanDownload = false;
        Title = "正在下载并校验";
        try
        {
            _download = await _client!.DownloadAsync(_release, new Progress<int>(value => Percent = value), operation.Token);
            if (operation.IsCancellationRequested) return;
            if (OperatingSystem.IsWindows())
            {
                if (!_canExit!())
                {
                    Message = "已暂停更新，请先保存模型并结束编辑。";
                    Title = "等待保存";
                    CanDownload = true;
                    return;
                }
                try
                {
                    WindowsUpdate.Start(_download, _release.Package!.Sha256);
                    IsOpen = false;
                    _exit!();
                }
                catch (Exception ex)
                {
                    Title = "无法启动升级程序";
                    Message = Localization.UiText.Get("UpdateManual") + $" {ex.Message}\n{_download}";
                    Saved = true;
                }
                return;
            }
            Title = "下载完成，SHA-256 校验通过";
            Message = Localization.UiText.Get("ExtractNew") + $"\n{_download}";
            Saved = true;
        }
        catch (Exception ex)
        {
            Title = "下载失败";
            Message = ReleaseClient.Describe(ex);
            CanDownload = true;
        }
        finally { Downloading = Busy = false; _operation = null; }
    }

    /// <summary>仅在点击时调用系统浏览器打开固定仓库页面。</summary>
    [RelayCommand]
    private async Task OpenReleaseAsync()
    {
        var url = _release?.Page ?? _client!.ReleasesPage;
        try { if (await _openPage!(url)) return; }
        catch (Exception) { }
        Message = Localization.UiText.Format("FailedBrowser", url);
    }

    /// <summary>打开已验证包所在目录，避免启动任何安装程序。</summary>
    [RelayCommand]
    private async Task LocateAsync()
    {
        if (!Saved || _download is null) return;
        try { if (await _openFolder!(Path.GetDirectoryName(_download)!)) return; }
        catch (Exception) { }
        Message = Localization.UiText.Get("FailedFolder") + $"\n{_download}";
    }

    /// <summary>关闭时取消未完成请求，不再自动提示同一版本，仍可手动进入。</summary>
    [RelayCommand]
    private void Close()
    {
        _operation?.Cancel();
        IsOpen = false;
    }
}
