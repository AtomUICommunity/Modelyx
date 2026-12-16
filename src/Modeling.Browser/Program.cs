using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Modeling.Application.Contracts;
using Modeling.Browser.ReverseEngineering;
using Modeling.Browser.Storage;
using Modeling.Workbench;
using Modeling.Workbench.Bootstrap;

namespace Modeling.Browser;

/// <summary>
/// WebAssembly 浏览器端应用程序启动入口，通过 Avalonia Browser 在 DOM 容器中渲染共享 AtomUI 工作台。
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class Program
{
    // 由发布参数选择独立静态站，不接受 URL 或 localStorage 切换。
#if MODELYX_SHOWCASE
    private const bool Showcase = true;
#else
    private const bool Showcase = false;
#endif

    /// <summary>
    /// 浏览器 WebAssembly 异步主入口，将工作台挂载至页面 <c>#out</c> 容器。
    /// </summary>
    /// <param name="args">浏览器启动参数。</param>
    /// <returns>表示应用启动完成的异步任务。</returns>
    public static Task Main(string[] args)
    {
        string? pageUrl = args.FirstOrDefault();
        Uri.TryCreate(pageUrl, UriKind.Absolute, out Uri? page);
        BrowserSqlServerCatalogReader? catalogReader = BrowserSqlServerCatalogReader.FromPageUrl(pageUrl);
        return BuildAvaloniaApp(Showcase ? null : catalogReader, Showcase ? null : page).StartBrowserAppAsync("out");
    }

    /// <summary>
    /// 构造浏览器端 Avalonia + AtomUI 应用构建器。
    /// </summary>
    /// <returns>已配置 AtomUI Ant Design 主题与字体的构建器。</returns>
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(null, null);

    /// <summary>
    /// 构造浏览器工作台，并启用当前页面部署提供的可选目录网关。
    /// </summary>
    /// <param name="catalogReader">当前页面同源的目录网关读取器。</param>
    /// <param name="page">当前页 URL，用于确定团队仓库同源地址。</param>
    /// <returns>用于创建浏览器工作台的应用构建器。</returns>
    private static AppBuilder BuildAvaloniaApp(ILiveDatabaseCatalogReader? catalogReader, Uri? page)
    {
        return AppBuilder.Configure(() => new App(DownloadTextFile, catalogReader, DownloadBinaryFile,
                new BrowserAuditFieldStore(), BrowserProjectDirectory.PickAsync,
                page?.Scheme is "http" or "https" ? page : null) { IsShowcase = Showcase, ReadAppearance = ReadAppearance, WriteAppearance = WriteAppearance })
            .ConfigureAtomUIWorkbench();
    }

    /// <summary>
    /// 将建议文件名与序列化后的文本发送给浏览器，使浏览器直接下载 UTF-8 内容。
    /// </summary>
    /// <param name="fileName">工作台提供的下载文件名，应包含目标扩展名。</param>
    /// <param name="content">模型 JSON 或 SQL 的完整文本。</param>
    [JSImport("downloadTextFile", "modeling.browser.storage")]
    private static partial void DownloadTextFile(string fileName, string content);

    /// <summary>将原始文件字节交给浏览器完成下载。</summary>
    /// <param name="fileName">默认文件名。</param>
    /// <param name="mediaType">文件 MIME 类型。</param>
    /// <param name="content">同步跨越互操作边界的原始字节。</param>
    [JSImport("downloadBinaryFile", "modeling.browser.storage")]
    private static partial void DownloadBinaryFile(string fileName, string mediaType, [JSMarshalAs<JSType.Array<JSType.Number>>] byte[] content);

    /// <summary>同步恢复当前站点外观，避免启动后再切换主题。</summary>
    [JSImport("readAppearance", "modeling.browser.storage")]
    private static partial string? ReadAppearance();

    /// <summary>写入本站点偏好，不向团队服务发送用户设置。</summary>
    [JSImport("writeAppearance", "modeling.browser.storage")]
    private static partial bool WriteAppearance(string json);
}
