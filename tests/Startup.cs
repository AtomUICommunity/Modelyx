#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
#:package Avalonia.Headless@12.1.6
#:property PublishAot=false
// dotnet run --file tests/Startup.cs -- desktop  （另测 file、browser、showcase）
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Application.Samples;
using Modeling.Persistence.Serialization;
using Modeling.Workbench.Bootstrap;
using Modeling.Workbench.Localization;
using Modeling.Workbench.ViewModels;

var mode = args.FirstOrDefault() ?? "desktop";
var settings = Directory.CreateTempSubdirectory("Modelyx-startup-");
Environment.SetEnvironmentVariable("MODELYX_SETTINGS_DIR", settings.FullName);
var path = Path.Combine(settings.FullName, "startup.mdl.json");
try
{
    if (mode == "file")
    {
        var model = SampleModelFactory.CreateBlankDocument();
        model.DisplayName = "Startup test";
        File.WriteAllText(path, new JsonDocumentSerializer().SerializeToJson(model));
    }

    IApplicationLifetime lifetime = mode switch
    {
        "desktop" or "file" => new ClassicDesktopStyleApplicationLifetime { Args = mode == "file" ? [path] : [] },
        "browser" or "showcase" => DispatchProxy.Create<ISingleViewApplicationLifetime, SingleViewLifetime>(),
        _ => throw new ArgumentException(mode)
    };
    AppBuilder.Configure(() => new Modeling.Workbench.App { IsShowcase = mode == "showcase" })
        .UseHeadless(new AvaloniaHeadlessPlatformOptions()).ConfigureAtomUIWorkbench().SetupWithLifetime(lifetime);
    var window = lifetime is IClassicDesktopStyleApplicationLifetime desktop
        ? desktop.MainWindow!
        : new Window { Content = ((ISingleViewApplicationLifetime)lifetime).MainView, Width = 1480, Height = 920 };
    window.Show();
    var workspace = (ModelWorkspaceViewModel)((Control)window.Content!).DataContext!;
    if (workspace.IsAppearanceOpen) workspace.FinishAppearanceCommand.Execute(null);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    do
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        if (mode != "file" || workspace.HasDocuments) break;
        timeout.Token.ThrowIfCancellationRequested();
        Thread.Sleep(10);
    } while (true);

    bool start = mode is "desktop" or "browser";
    bool visible = window.GetVisualDescendants().OfType<TextBlock>()
        .Any(t => t.IsEffectivelyVisible && t.Text == UiText.Get("StartModeling"));
    if (workspace.Documents.Count != (start ? 0 : 1) || visible != start)
        throw new InvalidOperationException($"{mode} 启动后工程数量或开始页可见性错误。");
    if (mode == "file" && workspace.ActiveDocument!.CurrentDocument.DisplayName != "Startup test")
        throw new InvalidOperationException("启动时未打开指定模型。");
    window.Close();
    Console.WriteLine($"Startup {mode} OK");
}
finally
{
    File.Delete(path);
    File.Delete(Path.Combine(settings.FullName, "appearance.json"));
    settings.Delete();
}

/// <summary>Avalonia 仅允许平台实现生命周期接口，测试只模拟浏览器宿主对 MainView 的读写。</summary>
public class SingleViewLifetime : DispatchProxy
{
    private Control? _mainView;

    /// <inheritdoc/>
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name == "get_MainView") return _mainView;
        if (targetMethod?.Name != "set_MainView") throw new NotSupportedException(targetMethod?.Name);
        _mainView = (Control?)args![0];
        return null;
    }
}
