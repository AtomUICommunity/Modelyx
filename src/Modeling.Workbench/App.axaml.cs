using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Modeling.Application.Contracts;
using Modeling.Workbench.Services;
using Modeling.Workbench.Services.AuditFields;
using Modeling.Workbench.ViewModels;
using Modeling.Workbench.Views;

namespace Modeling.Workbench;

/// <summary>
/// 跨平台 Avalonia + AtomUI 应用程序入口类，同时适配桌面多窗口生命周期（Windows/Linux/macOS）与浏览器单视图生命周期（WebAssembly）。
/// </summary>
public sealed partial class App : global::Avalonia.Application
{
    /// <summary>仅独立编译的浏览器展示站传入，正式版没有切换演示模式的菜单或 URL 参数。</summary>
    public bool IsShowcase { get; init; }

    /// <summary>使用当前桌面进程的工作区，供显式启动的 MCP 宿主在窗口就绪后绑定。</summary>
    public Action<ModelWorkspaceViewModel>? DesktopWorkspaceReady { get; init; }

    /// <summary>仅桌面宿主提供本机 MCP 实现。浏览器不注册监听服务。</summary>
    public Func<IDesktopMcpServer>? DesktopMcpFactory { get; init; }

    /// <summary>从当前站点存储读取外观偏好。</summary>
    public Func<string?>? ReadAppearance { get; init; }

    /// <summary>将确认后的选择保存到浏览器，返回写入结果。</summary>
    public Func<string, bool>? WriteAppearance { get; init; }

    private readonly Action<string, string>? _downloadBrowserTextFile;
    private readonly Action<string, string, byte[]>? _downloadBrowserBinaryFile;
    private readonly ILiveDatabaseCatalogReader? _liveDatabaseCatalogReader;
    private readonly IAuditFieldStore? _auditFieldStore;
    private readonly Func<Task<ISelectedProjectDirectory?>>? _pickProjectDirectory;
    private readonly Uri? _browserPage;

    /// <summary>
    /// 初始化应用程序实例。
    /// </summary>
    public App()
    {
    }

    /// <summary>
    /// 初始化桌面宿主并注入可用的数据库直连逆向适配器。
    /// </summary>
    /// <param name="liveDatabaseCatalogReader">由桌面入口装配的只读目录读取器。</param>
    public App(ILiveDatabaseCatalogReader liveDatabaseCatalogReader)
    {
        _liveDatabaseCatalogReader = liveDatabaseCatalogReader ?? throw new ArgumentNullException(nameof(liveDatabaseCatalogReader));
    }

    /// <summary>
    /// 初始化浏览器宿主，使用宿主提供的下载回调保存模型与导出文本。
    /// </summary>
    /// <param name="downloadBrowserTextFile">接收建议文件名与原始内容的浏览器下载回调。</param>
    /// <param name="liveDatabaseCatalogReader">浏览器宿主启用同源目录网关时使用的读取器。</param>
    /// <param name="downloadBrowserBinaryFile">发送文件名、MIME 类型和原始文件字节的下载回调。</param>
    public App(Action<string, string> downloadBrowserTextFile, ILiveDatabaseCatalogReader? liveDatabaseCatalogReader = null,
        Action<string, string, byte[]>? downloadBrowserBinaryFile = null)
        : this(downloadBrowserTextFile, liveDatabaseCatalogReader, downloadBrowserBinaryFile, new MemoryAuditFieldStore()) { }

    /// <summary>建立浏览器工作台，个人字段库由宿主的同站点持久存储提供。</summary>
    /// <param name="downloadBrowserTextFile">接收文本文件和内容的浏览器下载回调。</param>
    /// <param name="liveDatabaseCatalogReader">可选的数据库目录网关读取器。</param>
    /// <param name="downloadBrowserBinaryFile">接收下载文件类型和字节的浏览器回调。</param>
    /// <param name="auditFieldStore">当前站点的个人字段库存储。</param>
    /// <param name="pickProjectDirectory">打开本地目录读取范围的浏览器委托。</param>
    public App(Action<string, string> downloadBrowserTextFile, ILiveDatabaseCatalogReader? liveDatabaseCatalogReader,
        Action<string, string, byte[]>? downloadBrowserBinaryFile, IAuditFieldStore auditFieldStore,
        Func<Task<ISelectedProjectDirectory?>>? pickProjectDirectory = null)
        : this(downloadBrowserTextFile, liveDatabaseCatalogReader, downloadBrowserBinaryFile, auditFieldStore, pickProjectDirectory, null) { }

    /// <summary>建立浏览器工作台并使用当前页面的同源团队仓库地址。</summary>
    /// <param name="downloadBrowserTextFile">文本下载回调。</param>
    /// <param name="liveDatabaseCatalogReader">可选的数据库目录读取器。</param>
    /// <param name="downloadBrowserBinaryFile">二进制文件下载回调。</param>
    /// <param name="auditFieldStore">浏览器站点个人字段库存储。</param>
    /// <param name="pickProjectDirectory">本地工程目录读取回调。</param>
    /// <param name="browserPage">用于确定团队仓库同源地址的页面 URL。</param>
    public App(Action<string, string> downloadBrowserTextFile, ILiveDatabaseCatalogReader? liveDatabaseCatalogReader,
        Action<string, string, byte[]>? downloadBrowserBinaryFile, IAuditFieldStore auditFieldStore,
        Func<Task<ISelectedProjectDirectory?>>? pickProjectDirectory, Uri? browserPage)
    {
        _auditFieldStore = auditFieldStore;
        _downloadBrowserTextFile = downloadBrowserTextFile ?? throw new ArgumentNullException(nameof(downloadBrowserTextFile));
        _liveDatabaseCatalogReader = liveDatabaseCatalogReader;
        _downloadBrowserBinaryFile = downloadBrowserBinaryFile;
        _pickProjectDirectory = pickProjectDirectory;
        _browserPage = browserPage;
    }

    /// <summary>
    /// 加载声明式应用资源与基础样式。
    /// </summary>
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>
    /// 在框架初始化完成后，根据当前宿主生命周期装配桌面主窗口或浏览器单视图工作台。
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MainWindow mainWindow = new();
            AvaloniaPlatformService platformService = new(() => mainWindow);
            string appDataDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string libraryPath = Path.Combine(appDataDir, "Modelyx", "audit-fields.json");
            string legacyLibraryPath = Path.Combine(appDataDir, "AtomPD", "audit-fields.json");
            if (!File.Exists(libraryPath) && File.Exists(legacyLibraryPath))
            {
                libraryPath = legacyLibraryPath;
            }
            var workspace = WorkbenchViewModel.CreateWorkspace(platformService, _liveDatabaseCatalogReader, new FileAuditFieldStore(libraryPath));
            string settings = Environment.GetEnvironmentVariable("MODELYX_SETTINGS_DIR") ?? Path.Combine(appDataDir, "Modelyx");
            workspace.GenerationHistoryDirectory = Path.Combine(settings, "generation");
            string appearance = Path.Combine(settings, "appearance.json");
            workspace.InitializeAppearance(() => File.Exists(appearance) ? File.ReadAllText(appearance) : null, json =>
            {
                Directory.CreateDirectory(settings);
                var temp = appearance + "." + Guid.NewGuid().ToString("N");
                File.WriteAllText(temp, json);
                File.Move(temp, appearance, true);
            });
            // 只订阅独立桌面发行，避免把其他宿主的入口版本当作 Modelyx 桌面版本。
            if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "Modelyx")
            {
                workspace.Updates.Initialize(settings, () => workspace.Documents.All(d => !d.HasUnsavedChanges)
                    && workspace.CanPromptUpdate(), mainWindow.Close, uri => mainWindow.Launcher.LaunchUriAsync(uri),
                    path => mainWindow.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)));
                mainWindow.Opened += (_, _) => _ = workspace.Updates.WatchAsync(workspace.CanPromptUpdate);
                mainWindow.Closed += (_, _) => workspace.Updates.Stop();
            }
            if (DesktopMcpFactory is not null)
            {
                workspace.Ai.Attach(DesktopMcpFactory(), platformService, async () =>
                {
                    var folders = await mainWindow.StorageProvider.OpenFolderPickerAsync(new() { Title = "授权 MCP 访问模型目录" });
                    using var folder = folders.FirstOrDefault();
                    return folder?.Path.IsFile == true ? folder.Path.LocalPath : null;
                });
                mainWindow.Closed += (_, _) => workspace.Ai.StopCommand.Execute(null);
            }
            mainWindow.DataContext = workspace;
            var files = desktop.Args?.Where(a => !a.StartsWith('-') && !string.IsNullOrWhiteSpace(a)).ToArray() ?? [];
            if (files.Length == 0) workspace.Open(workspace.ActiveDocument!);
            else
            {
                mainWindow.Opened += async (_, _) =>
                {
                    foreach (var path in files)
                    {
                        if (workspace.ActiveDocument is not { } active) break;
                        await active.OpenModelPathAsync(path);
                        if (active.IsFileDialogOpen) break;
                    }
                };
            }
            if (DesktopWorkspaceReady is not null)
                mainWindow.Opened += (_, _) => DesktopWorkspaceReady(workspace);
            desktop.MainWindow = mainWindow;
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            WorkspaceView workbenchView = new();
            AvaloniaPlatformService platformService = new(() => workbenchView, _downloadBrowserTextFile,
                _downloadBrowserBinaryFile, _pickProjectDirectory);
            var workspace = WorkbenchViewModel.CreateWorkspace(platformService, _liveDatabaseCatalogReader, _auditFieldStore ?? new MemoryAuditFieldStore());
            if (ReadAppearance is not null && WriteAppearance is not null)
                workspace.InitializeAppearance(ReadAppearance, json =>
                {
                    if (!WriteAppearance(json)) throw new IOException("浏览器禁止保存偏好。");
                });
            if (_browserPage is not null) workspace.Team.ConnectToPage(_browserPage);
            if (IsShowcase)
                workspace.ActiveDocument!.LoadEnterpriseSampleCommand.Execute(null);
            else
                workspace.Open(workspace.ActiveDocument!);
            workbenchView.DataContext = workspace;
            singleView.MainView = workbenchView;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
