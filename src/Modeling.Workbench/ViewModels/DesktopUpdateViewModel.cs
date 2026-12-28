using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Updates;

namespace Modeling.Workbench.ViewModels;

/// <summary>协调手动查询、服务推送、非阻塞后台下载与未保存工程友好的重启安装流程。所有显示状态只在窗口线程更新。</summary>
public sealed partial class DesktopUpdateViewModel : ObservableObject
{
    private ReleaseClient? _client;
    private ReleaseInfo? _release;
    private Func<Uri, Task<bool>>? _openPage;
    private Func<string, Task<bool>>? _openFolder;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _operation;
    private string? _download;
    private Version? _downloadedVersion;
    private Func<UpdateExitReadiness>? _inspectReadiness;
    private Func<Task<bool>>? _saveAll;
    private Action<Action>? _confirmCloseAndRun;
    private Action<WorkbenchViewModel>? _activateDocument;
    private Action? _exit;
    private Action<string, string>? _startInstaller;

    /// <summary>下载按钮文案：下载阶段不再强制退出程序，故统一提示“下载更新”。</summary>
    public string DownloadLabel => Localization.UiText.Get("DownloadUpdate");

    /// <summary>只有独立桌面宿主提供更新入口。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowStatusPill))]
    private bool _enabled;

    /// <summary>控制右上角非阻塞更新浮卡是否展开；展开期间不再禁用背景工作台。</summary>
    [ObservableProperty] private bool _isOpen;

    /// <summary>当前网络检查、下载或批量保存任务运行期间隐藏重复提交入口。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowStatusPill)), NotifyPropertyChangedFor(nameof(PillText))]
    private bool _busy;

    /// <summary>版本、故障或完成状态标题。</summary>
    [ObservableProperty] private string _title = "";

    /// <summary>包信息、失败原因或下一步操作说明。</summary>
    [ObservableProperty] private string _message = "";

    /// <summary>仅新版本且存在经过来源验证的平台包、尚未下载就绪时显示下载入口。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowStatusPill)), NotifyPropertyChangedFor(nameof(PillText))]
    private bool _canDownload;

    /// <summary>非 Windows 平台或手动安装回退时，通过摘要校验后允许定位下载目录。</summary>
    [ObservableProperty] private bool _saved;

    /// <summary>Windows 平台已完成下载并通过 SHA-256 校验，随时可直接重启安装，无需重新检查或下载。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowStatusPill)), NotifyPropertyChangedFor(nameof(PillText)), NotifyPropertyChangedFor(nameof(CanDirectRestart))]
    private bool _isReadyToInstall;

    /// <summary>正在启动升级程序并退出窗口时显示成功过渡提示。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowStatusPill)), NotifyPropertyChangedFor(nameof(PillText)), NotifyPropertyChangedFor(nameof(CanDirectRestart))]
    private bool _isRestarting;

    /// <summary>仅在实际传输发行包时显示进度条与后台下载提示。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowStatusPill)), NotifyPropertyChangedFor(nameof(PillText))]
    private bool _downloading;

    /// <summary>按声明文件长度计算的下载百分比。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PillText))]
    private int _percent;

    /// <summary>当前阻止立即重启安装的具体未保存模型或弹窗清单。</summary>
    public ObservableCollection<UpdateBlockingItem> BlockingItems { get; } = [];

    /// <summary>是否存在阻止立即重启安装的阻塞项。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowStatusPill)), NotifyPropertyChangedFor(nameof(PillText)), NotifyPropertyChangedFor(nameof(CanDirectRestart))]
    private bool _hasBlockingItems;

    /// <summary>阻塞引导区标题摘要。</summary>
    [ObservableProperty] private string _blockingHeadline = "";

    /// <summary>是否允许执行「全部保存并重启安装」（存在本地未保存文档且无未关闭模态窗或保存中任务）。</summary>
    [ObservableProperty] private bool _canSaveAllToRestart;

    /// <summary>是否允许执行「逐一确认关闭」（存在未保存文档且当前无模态编辑弹窗或保存中任务）。</summary>
    [ObservableProperty] private bool _canConfirmCloseToRestart;

    /// <summary>是否可以直接点击「立即重启并安装」而无需先解决阻塞项。</summary>
    public bool CanDirectRestart => IsReadyToInstall && !HasBlockingItems && !IsRestarting;

    /// <summary>底部状态栏是否展示可点击的更新状态胶囊。</summary>
    public bool ShowStatusPill => Enabled && (Downloading || IsReadyToInstall || CanDownload || IsRestarting);

    /// <summary>底部状态栏更新胶囊展示的实时状态文案。</summary>
    public string PillText
    {
        get
        {
            string version = _release?.Version is { } v ? $"v{v}" : "";
            if (IsRestarting) return $"✓ 正在重启并安装 {version}…".Trim();
            if (Downloading) return $"↓ 正在下载更新 {Percent}%";
            if (IsReadyToInstall && HasBlockingItems) return $"⚠ 新版本 {version} 已就绪（有未保存工程）";
            if (IsReadyToInstall) return $"↑ 新版本 {version} 已就绪 · 重启安装";
            if (CanDownload) return $"↑ 发现新版本 {version}";
            return "";
        }
    }

    /// <summary>面板顶部标识当前进程版本和推送配置状态。</summary>
    public string Summary => Localization.UiText.Format("CurrentVersion", _client?.Current,
        _client?.IsPreview == true ? " " + Localization.UiText.Get("PreviewVersion") : "",
        Localization.UiText.Get(_client?.InvalidServer == true ? "InvalidPush" : _client?.Subscribed == true
            ? "PushEnabled" : Environment.GetEnvironmentVariable("MODELYX_UPDATE_SERVER") == "off" ? "ManualCheck" : "StartupCheck"));

    /// <summary>刷新版本栏与状态胶囊语言，保留当前检查、下载和已就绪缓存状态。</summary>
    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(DownloadLabel));
        OnPropertyChanged(nameof(PillText));
    }

    /// <summary>由独立桌面入口注入个人路径、就绪检查、保存/逐一关闭委托以及浏览器与目录打开能力。</summary>
    /// <param name="settings">本地配置目录路径。</param>
    /// <param name="inspectReadiness">检查当前工作区未保存文档与弹窗阻塞状态的委托。</param>
    /// <param name="saveAll">执行批量保存本地模型的异步委托。</param>
    /// <param name="confirmCloseAndRun">执行逐一询问关闭未保存文档的委托，仅在全部确认后调用后续回调。</param>
    /// <param name="activateDocument">切换到指定未保存模型页签的委托。</param>
    /// <param name="forceExit">在确认全部文档可安全关闭后直接关闭主窗口的委托。</param>
    /// <param name="openPage">使用系统浏览器打开 Release 页面的委托。</param>
    /// <param name="openFolder">打开已下载安装包所在目录的委托。</param>
    /// <param name="startInstaller">可选的安装程序启动委托；未指定时在 Windows 上调用 <see cref="WindowsUpdate.Start"/>。</param>
    internal void Initialize(
        string settings,
        Func<UpdateExitReadiness> inspectReadiness,
        Func<Task<bool>> saveAll,
        Action<Action> confirmCloseAndRun,
        Action<WorkbenchViewModel> activateDocument,
        Action forceExit,
        Func<Uri, Task<bool>> openPage,
        Func<string, Task<bool>> openFolder,
        Action<string, string>? startInstaller = null)
    {
        _client = new(ReleaseChannel.Desktop, settings);
        _inspectReadiness = inspectReadiness;
        _saveAll = saveAll;
        _confirmCloseAndRun = confirmCloseAndRun;
        _activateDocument = activateDocument;
        _exit = forceExit;
        _openPage = openPage;
        _openFolder = openFolder;
        _startInstaller = startInstaller;
        Enabled = true;
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>兼容旧版初始化签名，将其适配为结构化就绪检查。</summary>
    internal void Initialize(string settings, Func<bool> canExit, Action exit, Func<Uri, Task<bool>> openPage, Func<string, Task<bool>> openFolder) =>
        Initialize(
            settings,
            () => canExit()
                ? UpdateExitReadiness.Ready
                : new UpdateExitReadiness([new UpdateBlockingItem("当前工作区", "存在未保存的模型或尚未关闭的编辑弹窗")], true, true, false, false),
            () => Task.FromResult(canExit()),
            continuation => { if (canExit()) continuation(); },
            _ => { },
            exit,
            openPage,
            openFolder);

    /// <summary>窗口就绪后启动单个订阅。推送到达时以非阻塞方式展示浮卡和状态栏胶囊。</summary>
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

    /// <summary>退出时停止订阅和未完成下载，等待临时文件清理由下载服务负责。</summary>
    internal void Stop() => _lifetime.Cancel();

    /// <summary>每次手动进入均重新检查，若远程版本与本地已校验缓存一致则直接复用已下载安装包。</summary>
    [RelayCommand]
    private async Task CheckAsync()
    {
        if (_client is null) return;
        if (Busy || Downloading)
        {
            IsOpen = true;
            return;
        }
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _operation = operation;
        ClearBlockers();
        Saved = false;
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

    /// <summary>统一处理手动和推送的结果；若本版本安装包已通过校验缓存，直接进入就绪状态免重复下载。</summary>
    private void Present(ReleaseInfo? release)
    {
        _release = release;
        Saved = CanDownload = IsReadyToInstall = false;
        ClearBlockers();
        if (release is null || !_client!.IsNewer(release.Version))
        {
            Title = release is null ? "暂无稳定发行" : "已是最新版本";
            Message = release is null ? "GitHub 上还没有桌面稳定版。" : Localization.UiText.Format("LatestStable", release.Version);
            return;
        }
        _client.MarkSeen(release.Version);

        // 若同一版本的安装包已在本地校验就绪，直接恢复就绪态，避免用户保存工程回来还要重下。
        if (OperatingSystem.IsWindows() && _downloadedVersion == release.Version && !string.IsNullOrEmpty(_download) && File.Exists(_download))
        {
            EnterReadyToInstallState();
            return;
        }

        Title = Localization.UiText.Format("UpdateFound", release.Version);
        if (release.Package is not { } package)
        {
            Message = "此版本暂无适合当前平台且带 SHA-256 摘要的包，请查看发布页。";
            return;
        }
        CanDownload = true;
        Message = $"{package.Name}   ·   {package.Size / 1048576d:0.##} MB\n"
            + Localization.UiText.Get("VerifyDownload") + " "
            + (OperatingSystem.IsWindows()
                ? "支持先在后台下载校验，期间不影响继续编辑或保存工程。"
                : Localization.UiText.Get("ManualExtract"));
    }

    /// <summary>测试或内部流程直接注入已校验缓存包以进入待重启状态。</summary>
    internal void SetDownloadedPackageForTest(ReleaseInfo release, string packagePath)
    {
        _release = release;
        _download = packagePath;
        _downloadedVersion = release.Version;
        CanDownload = false;
        EnterReadyToInstallState();
    }

    /// <summary>下载并校验安装包；不再因为存在未保存工程而阻止下载，用户可收起卡片在后台下载。</summary>
    [RelayCommand]
    private async Task DownloadAsync()
    {
        if (Busy || !CanDownload || _release is null) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _operation = operation;
        ClearBlockers();
        Busy = Downloading = true;
        Percent = 0;
        CanDownload = false;
        Title = "正在下载并校验";
        Message = "下载完成后将自动校验 SHA-256，你可以点击「收起」在后台下载并继续处理工程。";
        try
        {
            _download = await _client!.DownloadAsync(_release, new Progress<int>(value => Percent = value), operation.Token);
            if (operation.IsCancellationRequested) return;
            _downloadedVersion = _release.Version;
            if (OperatingSystem.IsWindows())
            {
                EnterReadyToInstallState();
                return;
            }
            Title = "下载完成，SHA-256 校验通过";
            Message = Localization.UiText.Get("ExtractNew") + $"\n{_download}";
            Saved = true;
        }
        catch (OperationCanceledException)
        {
            Title = Localization.UiText.Format("UpdateFound", _release.Version);
            Message = "已取消本次下载，可随时重新下载。";
            CanDownload = true;
        }
        catch (Exception ex)
        {
            Title = "下载失败";
            Message = ReleaseClient.Describe(ex);
            CanDownload = true;
        }
        finally { Downloading = Busy = false; _operation = null; }
    }

    /// <summary>进入 Windows 校验就绪态，并根据当前工作区状态展示直接重启或未保存工程引导。</summary>
    private void EnterReadyToInstallState()
    {
        IsReadyToInstall = true;
        CanDownload = false;
        Saved = false;
        RefreshReadinessState();
    }

    /// <summary>刷新当前工作区阻塞清单并同步浮卡文案与按钮状态。</summary>
    /// <returns>最新检查出的工作区就绪状态。</returns>
    internal UpdateExitReadiness RefreshReadinessState()
    {
        var readiness = _inspectReadiness?.Invoke() ?? UpdateExitReadiness.Ready;
        BlockingItems.Clear();
        foreach (var item in readiness.Items) BlockingItems.Add(item);
        HasBlockingItems = BlockingItems.Count > 0;
        CanSaveAllToRestart = readiness.HasLocalUnsavedDocuments && !readiness.HasActiveModals && !readiness.HasSaveInProgress;
        CanConfirmCloseToRestart = readiness.HasAnyUnsavedDocuments && !readiness.HasActiveModals && !readiness.HasSaveInProgress;

        if (HasBlockingItems)
        {
            Title = "更新包已就绪 · 待保存工程后重启";
            Message = "安装包已通过 SHA-256 校验并缓存到本地（无需重新下载）。可直接保存或逐一处理下方项目后重启：";
            BlockingHeadline = readiness.HasAnyUnsavedDocuments
                ? $"还有 {BlockingItems.Count} 项未处理（点击模型名称可直接跳转页签）"
                : $"请先完成或关闭以下 {BlockingItems.Count} 项界面操作后再重启";
        }
        else if (IsReadyToInstall)
        {
            Title = $"新版本 v{_release?.Version} 已就绪";
            Message = "当前打开的工程均已保存（无需手动关闭工程）。点击下方按钮将安全退出、安装并自动重启。";
            BlockingHeadline = "";
        }

        OnPropertyChanged(nameof(PillText));
        OnPropertyChanged(nameof(CanDirectRestart));
        return readiness;
    }

    /// <summary>点击「立即重启并安装」时重新核对工作区状态；无阻塞直接启动安装器并退出，有阻塞则展开交互引导。</summary>
    [RelayCommand]
    private void InstallAndRestart()
    {
        if (Busy || IsRestarting || !IsReadyToInstall || string.IsNullOrEmpty(_download) || _release?.Package is null) return;
        var readiness = RefreshReadinessState();
        if (!readiness.CanExitDirectly)
        {
            IsOpen = true;
            return;
        }
        LaunchInstallerAndExit();
    }

    /// <summary>一键保存全部有修改的本地模型；全部保存且无剩余阻塞项时立即安全启动升级程序并重启。</summary>
    [RelayCommand]
    private async Task SaveAllAndRestartAsync()
    {
        if (Busy || IsRestarting || !IsReadyToInstall || _saveAll is null) return;
        Busy = true;
        Title = "正在保存全部模型…";
        Message = "正在按页签顺序保存所有修改，保存完成后将自动重启安装。";
        try
        {
            await _saveAll();
        }
        finally
        {
            Busy = false;
        }
        var readiness = RefreshReadinessState();
        if (readiness.CanExitDirectly)
        {
            LaunchInstallerAndExit();
        }
        else
        {
            IsOpen = true;
            Message = "部分模型或界面操作尚未处理完成（例如取消了另存为或存在未提交团队副本），请处理下方剩余项后重试。";
        }
    }

    /// <summary>收起更新卡片并调用主窗口逐一确认关闭流程；仅在用户确认处理全部未保存文档后才启动升级程序。</summary>
    [RelayCommand]
    private void ConfirmCloseAndRestart()
    {
        if (Busy || IsRestarting || !IsReadyToInstall || _confirmCloseAndRun is null) return;
        var readiness = RefreshReadinessState();
        if (readiness.HasActiveModals || readiness.HasSaveInProgress)
        {
            IsOpen = true;
            Message = "请先完成正在保存的任务或关闭当前编辑弹窗，再执行逐一确认关闭。";
            return;
        }
        if (readiness.CanExitDirectly)
        {
            LaunchInstallerAndExit();
            return;
        }

        // 先收起浮卡让出工作台视野，确保用户能清楚看到每个模型的保存/放弃/取消提示。
        IsOpen = false;
        _confirmCloseAndRun(() =>
        {
            // 仅在全部未保存文档均确认处理且用户未取消时，才真正启动升级程序并退出窗口。
            LaunchInstallerAndExit();
        });
    }

    /// <summary>点击阻塞项清单中的模型名称时直接切换到对应页签，背景工作台完全可操作。</summary>
    /// <param name="item">用户点击的阻塞项。</param>
    [RelayCommand]
    private void JumpToBlockingItem(UpdateBlockingItem? item)
    {
        if (item?.Document is { } doc)
            _activateDocument?.Invoke(doc);
    }

    /// <summary>点击底部状态栏胶囊时展开或收起更新浮卡，展开就绪态时自动刷新未保存文档列表。</summary>
    [RelayCommand]
    private void ToggleFromPill()
    {
        if (IsOpen)
        {
            IsOpen = false;
            return;
        }
        if (IsReadyToInstall) RefreshReadinessState();
        IsOpen = true;
    }

    /// <summary>将浮卡收起到状态栏，不取消后台下载，也不丢弃已校验缓存包。</summary>
    [RelayCommand]
    private void Minimize() => IsOpen = false;

    /// <summary>仅在确认全部文档可安全退出后启动升级安装器并关闭主窗口。</summary>
    private void LaunchInstallerAndExit()
    {
        if (string.IsNullOrEmpty(_download) || _release?.Package is null) return;
        if (!File.Exists(_download))
        {
            IsReadyToInstall = false;
            CanDownload = true;
            IsOpen = true;
            Title = "安装包缓存已失效";
            Message = "临时下载文件已不存在，请重新点击「下载更新」。";
            return;
        }
        try
        {
            IsRestarting = true;
            Title = $"正在重启并安装 v{_release.Version}";
            Message = "所有工程已安全处理完毕，正在启动升级程序并退出 Modelyx…";
            if (_startInstaller is not null)
                _startInstaller(_download, _release.Package.Sha256);
            else if (OperatingSystem.IsWindows())
                WindowsUpdate.Start(_download, _release.Package.Sha256);
            IsOpen = false;
            _exit?.Invoke();
        }
        catch (Exception ex)
        {
            IsRestarting = false;
            IsOpen = true;
            Title = "无法启动升级程序";
            Message = Localization.UiText.Get("UpdateManual") + $" {ex.Message}\n{_download}";
            Saved = true;
        }
    }

    /// <summary>清空当前阻塞清单状态。</summary>
    private void ClearBlockers()
    {
        BlockingItems.Clear();
        HasBlockingItems = false;
        CanSaveAllToRestart = false;
        CanConfirmCloseToRestart = false;
        BlockingHeadline = "";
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

    /// <summary>取消进行中的请求并关闭浮卡；若已下载就绪则仅收起到状态栏，避免重复下载。</summary>
    [RelayCommand]
    private void Close()
    {
        if (Downloading || Busy) _operation?.Cancel();
        IsOpen = false;
    }
}
