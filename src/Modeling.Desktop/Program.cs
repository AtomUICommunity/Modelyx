using Avalonia;
using Modeling.Database.SqlServer.ReverseEngineering;
using Modeling.Workbench;
using Modeling.Workbench.Bootstrap;

namespace Modeling.Desktop;

/// <summary>
/// 桌面端应用程序启动入口（支持 Windows、Linux 与 macOS 跨平台桌面运行）。
/// </summary>
public static class Program
{
    /// <summary>
    /// 桌面应用主入口，使用经典多窗口桌面生命周期启动 AtomUI 数据建模工作台。
    /// </summary>
    /// <param name="args">命令行参数数组。</param>
    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--mcp-stdio"])
        {
            Environment.ExitCode = Modelyx.Mcp.DesktopMcpServer.BridgeAsync().GetAwaiter().GetResult();
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>
    /// 构造并配置 Avalonia 桌面应用构建器（同时供 IDE 预览器识别）。
    /// </summary>
    /// <returns>已启用平台检测与 AtomUI Ant Design 主题的构建器。</returns>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure(() => new App(new LiveCatalogReader()) { DesktopMcpFactory = () => new Modelyx.Mcp.DesktopMcpServer() })
            .UsePlatformDetect()
            .ConfigureAtomUIWorkbench()
            .LogToTrace();
    }
}
