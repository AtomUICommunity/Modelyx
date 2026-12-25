#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
#:package Avalonia.Headless@12.2.2
// dotnet run --file tests/Localization.cs
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Workbench.Bootstrap;
using Modeling.Workbench.Localization;
using Modeling.Workbench.Services;
using Modeling.Workbench.ViewModels;
using Modeling.Workbench.Views;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

AppBuilder.Configure(() => new Modeling.Workbench.App())
    .UseHeadless(new AvaloniaHeadlessPlatformOptions()).ConfigureAtomUIWorkbench().SetupWithoutStarting();

var workspace = WorkbenchViewModel.CreateWorkspace(new AvaloniaPlatformService(() => null), null);
string? saved = null;
workspace.InitializeAppearance(() => null, json => saved = json);
var document = workspace.ActiveDocument!;
var view = new WorkspaceView { DataContext = workspace };
var window = new Window { Content = view, Width = 1480, Height = 920 };
window.Show();
void Refresh()
{
    Dispatcher.UIThread.RunJobs();
    window.UpdateLayout();
}

Refresh();
var picker = view.GetVisualDescendants().OfType<ComboBox>().Single(c => c.ItemsSource == workspace.LanguageNames);
var culture = CultureInfo.CurrentCulture;
string[] fileHeaders = ["文件(_F)", "_File", "ファイル(_F)"];
string[] welcome = ["欢迎使用 Modelyx", "Welcome to Modelyx", "Modelyx へようこそ"];
foreach (int index in new[] { 0, 1, 2, 0, 2 })
{
    picker.SelectedIndex = index;
    Refresh();
    var messages = view.GetVisualDescendants().OfType<TextBlock>().Where(x => x.IsEffectivelyVisible).Select(x => x.Text).ToArray();
    Check(messages.Contains(welcome[index]) && messages.Contains(UiText.Get("ClassicCad")), "语言预览没有即时更新");
    Check(view.GetVisualDescendants().OfType<MenuItem>().Any(x => Equals(x.Header, fileHeaders[index])), "菜单语言没有更新");
    Check(workspace.Ai.InstallPrompt.Contains("--mcp-stdio") && workspace.Ai.InstallPrompt.Contains("workbench_status"), "切换语言破坏了 MCP 参数");
    Check(workspace.Ai.InstallPrompt.Contains(Environment.ProcessPath!), "切换语言破坏了程序路径");
    Check(saved is null && workspace.IsFirstRun, "预览时提前保存了设置");
}

workspace.SqlPreviewFormat.IncludeDbo = true;
workspace.FinishAppearanceCommand.Execute(null);
Refresh();
using var json = JsonDocument.Parse(saved!);
Check(json.RootElement.GetProperty("Language").GetString() == "ja-JP", "未保存语言代码");
document.ShowNewModelCommand.Execute(null);
document.NewModelName = "保存";
document.NewModelSearchQuery = "物理データ";
Refresh();
Check(document.FilteredModelTypes.Single().ShortCode == "PDM", "无法使用本地化名称搜索");
Check(view.GetVisualDescendants().OfType<TextBlock>().Any(x => x.IsEffectivelyVisible && x.Text == "物理データモデル"), "新建窗口翻译缺失");
document.NewModelSearchQuery = "";
Check(document.NewModelName == "保存", "模型筛选覆盖了手动输入的名称");
document.CreateNewModelCommand.Execute(null);
Refresh();
var active = workspace.ActiveDocument!;
var model = active.CurrentDocument;
var dirty = active.HasUnsavedChanges;
active.DdlPreviewScript = "select N'保存' as [设置]";
workspace.ShowAppearanceCommand.Execute(null);
picker.SelectedIndex = 1;
Refresh();
Check(active.StatusMessage == "Created “保存”.", "状态栏未按当前语言显示原始模型名");
Check(model.DisplayName == "保存" && active.CurrentDocument == model && active.HasUnsavedChanges == dirty, "切换语言改变了模型");
Check(active.DdlPreviewScript == "select N'保存' as [设置]" && culture == CultureInfo.CurrentCulture, "SQL 或区域设置发生了变化");
workspace.FinishAppearanceCommand.Execute(null);
Refresh();
active.QuickPaletteQuery = "language";
Check(active.QuickPaletteResults.Any(i => i.ActionKey == "Theme"), "速搜未找到语言设置");
workspace.InitializeAppearance(() => """{"Completed":true,"Theme":"ClassicCad"}""", _ => { });
Check(!workspace.IsFirstRun && workspace.LanguageIndex == 0, "旧版偏好应保持中文并跳过引导");
workspace.InitializeAppearance(() => saved, _ => { });
Check(workspace.LanguageIndex == 1 && workspace.SqlPreviewFormat.IncludeDbo, "未恢复语言或 SQL 偏好");
workspace.InitializeAppearance(() => """{"Language":"invalid"}""", _ => { });
Check(workspace.LanguageIndex == 0, "不支持的语言应回退到简体中文");
window.Close();
Console.WriteLine("Localization OK");
