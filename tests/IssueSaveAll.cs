#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
#:package Avalonia.Headless@12.2.2
#:property PublishAot=false
// dotnet run --file tests/IssueSaveAll.cs
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Modeling.Persistence.Serialization;
using Modeling.Persistence.Workspace;
using Modeling.Workbench.Bootstrap;
using Modeling.Workbench.Services;
using Modeling.Workbench.ViewModels;
using Modeling.Workbench.Views;

/// <summary>断言保存后的工作区状态，报错时保留操作场景。</summary>
/// <param name="condition">必须成立的条件。</param>
/// <param name="reason">检查失败时显示的具体原因。</param>
static void Check(bool condition, string reason)
{
    if (!condition) throw new InvalidOperationException(reason);
}

/// <summary>在模拟桌面线程上等待文件操作及其界面回调，超时或异常时终止脚本。</summary>
/// <param name="operation">正在执行的工作台命令。</param>
static void Wait(Task operation)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    while (!operation.IsCompleted)
    {
        Dispatcher.UIThread.RunJobs();
        timeout.Token.ThrowIfCancellationRequested();
        Thread.Sleep(5);
    }
    operation.GetAwaiter().GetResult();
    Dispatcher.UIThread.RunJobs();
}

AppBuilder.Configure(() => new Modeling.Workbench.App())
    .UseHeadless(new AvaloniaHeadlessPlatformOptions()).ConfigureAtomUIWorkbench().SetupWithoutStarting();
var temp = Directory.CreateTempSubdirectory("Modelyx-save-");
var picker = new SavePicker(temp.FullName);
var workspace = WorkbenchViewModel.CreateWorkspace(picker, null);
workspace.InitializeAppearance(() => """{"Completed":true}""", _ => { });

/// <summary>从实际新建向导建立尚无文件路径的模型，验证首次关闭行为。</summary>
/// <param name="name">同时用作临时文件名的模型名。</param>
/// <returns>新建模型所在页签。</returns>
WorkbenchViewModel Create(string name)
{
    var active = workspace.ActiveDocument!;
    active.ShowNewModelCommand.Execute(null);
    active.NewModelName = name;
    active.CreateNewModelCommand.Execute(null);
    return workspace.ActiveDocument!;
}

try
{
    var window = new MainWindow { DataContext = workspace };
    window.Show();
    Wait(Task.CompletedTask);
    var first = Create("first");
    first.AddDiagramCommand.Execute(null);
    first.UndoCommand.Execute(null);
    first.CloseModelCommand.Execute(null);
    Check(first.IsCloseConfirmation && first.HasUnsavedChanges && !first.CanUndo, "首次保存前撤销回初始状态，关闭仍应询问");
    first.CancelFileDialogCommand.Execute(null);
    var second = Create("second");
    var third = Create("third");
    third.QuickPaletteQuery = "Ctrl+Alt+S";
    Check(third.QuickPaletteResults.Any(item => item.TargetId == "SaveAll"), "速搜缺少全部保存");

    // 第一项成功，第二项取消。重试时不得再次询问第一项，也不得提前写入第三项。
    picker.CancelAt = 2;
    Wait(workspace.SaveAllCommand.ExecuteAsync(null));
    Check(picker.Count == 2 && !first.HasUnsavedChanges && second.HasUnsavedChanges && third.HasUnsavedChanges
        && workspace.ActiveDocument == second, "取消时应停在第二项");
    picker.Fail = true;
    Wait(workspace.SaveAllCommand.ExecuteAsync(null));
    Check(picker.Count == 3 && second.HasUnsavedChanges && second.IsFileMessageOpen && second.FileMessageText.Contains("test failure")
        && third.HasUnsavedChanges, "写入错误必须保留错误对话框，不继续后续页签");
    second.CancelFileDialogCommand.Execute(null);
    picker.Fail = false;
    workspace.ActiveDocument = first;
    Wait(workspace.SaveAllCommand.ExecuteAsync(null));
    Check(picker.Count == 5 && workspace.ActiveDocument == first && workspace.Documents.All(d => !d.HasUnsavedChanges),
        "重试应跳过已保存项并保持当前页签");

    // 单纯检查与只读评审不能修改模型。自定义规则应支持撤销、重做以及 JSON 保存后重开。
    second.OpenCheckModelCommand.Execute(null);
    second.ConfirmCheckModelCommand.Execute(null);
    Check(!second.HasUnsavedChanges && !second.CanUndo && second.CurrentDocument.CheckSettings is null, "默认检查产生了写入");
    second.CurrentUserRole = "Reviewer";
    second.OpenCheckModelCommand.Execute(null);
    second.CheckRules[0].IsEnabled = false;
    second.ConfirmCheckModelCommand.Execute(null);
    Check(second.CurrentDocument.CheckSettings is null && !second.HasUnsavedChanges, "只读检查改写了模型设置");
    second.CurrentUserRole = "Architect";
    second.OpenCheckModelCommand.Execute(null);
    second.CheckRules[0].IsEnabled = false;
    second.ConfirmCheckModelCommand.Execute(null);
    Check(second.HasUnsavedChanges && second.CurrentDocument.CheckSettings?.RuleOverrides.Count == 1, "修改检查规则未标记保存");
    second.UndoCommand.Execute(null);
    second.OpenCheckModelCommand.Execute(null);
    Check(second.CheckRules[0].IsEnabled && !second.HasUnsavedChanges, "撤销未恢复默认规则");
    second.CancelCheckModelCommand.Execute(null);
    second.RedoCommand.Execute(null);
    Wait(workspace.SaveAllCommand.ExecuteAsync(null));
    Check(!second.HasUnsavedChanges, "检查规则未保存");

    // 先编辑再另存，写入未完成时撤销。旧版误认为退回原位置后内容已保存，可能直接退出。
    first.AddDiagramCommand.Execute(null);
    picker.Pause = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    Task saving = first.SaveModelAsCommand.ExecuteAsync(null);
    Check(!saving.IsCompleted && picker.Count == 6, "未进入异步另存流程");
    first.UndoCommand.Execute(null);
    first.CloseModelCommand.Execute(null);
    window.Close();
    Check(window.IsVisible && workspace.Documents.Contains(first) && !first.IsCloseConfirmation, "写入尚未完成时不得提前关闭页签或退出");
    Wait(first.SaveJsonModelCommand.ExecuteAsync(null));
    picker.Pause.SetResult();
    Wait(saving);
    Check(first.HasUnsavedChanges && first.CanRedo, "写入期间撤销，当前内容与磁盘不同");
    first.RedoCommand.Execute(null);
    Check(!first.HasUnsavedChanges, "重做回实际写入的版本时应恢复已保存状态");
    first.UndoCommand.Execute(null);
    Wait(workspace.SaveAllCommand.ExecuteAsync(null));
    var saved = new JsonDocumentSerializer().DeserializeFromJson(File.ReadAllText(Path.Combine(temp.FullName, "first.mdl.json")));
    Check(saved.Document?.Diagrams.Count == 1 && picker.Count == 6 && !first.HasUnsavedChanges, "已有路径的模型应覆盖原 JSON，不再次弹窗");

    var path = Path.Combine(temp.FullName, "first.mdl.json");
    first.AddDiagramCommand.Execute(null);
    File.WriteAllText(path, "external change");
    Wait(workspace.SaveAllCommand.ExecuteAsync(null));
    Check(first.IsFileMessageOpen && first.HasUnsavedChanges && File.ReadAllText(path) == "external change"
        && !temp.GetFiles("*.tmp").Any(), "原始 JSON 被其他程序修改后不得覆盖");
    first.CancelFileDialogCommand.Execute(null);
    first.UndoCommand.Execute(null);

    var count = workspace.Documents.Count;
    first.NewBlankModelCommand.Execute(null);
    Check(workspace.Documents.Count == count + 1 && workspace.ActiveDocument!.HasUnsavedChanges
        && workspace.ActiveDocument != first && !first.HasUnsavedChanges, "新建空白模型覆盖了已有页签");
    var last = workspace.ActiveDocument!;
    second.AddDiagramCommand.Execute(null);
    window.Close();
    Check(second.IsCloseConfirmation, "关闭时未询问第二个页签");
    second.DiscardAndCloseCommand.Execute(null);
    Wait(Task.CompletedTask);
    Check(last.IsCloseConfirmation, "未继续确认新建模型");
    // 模拟其他客户端在退出确认期间改动已处理过的模型。
    var edit = second.CurrentDocument.Clone();
    edit.DisplayName = "edited while closing";
    second.ApplyAutomationChanges(edit);
    last.DiscardAndCloseCommand.Execute(null);
    Wait(Task.CompletedTask);
    Check(window.IsVisible && second.IsCloseConfirmation, "退出确认漏掉先前页签的新修改");
    second.CancelFileDialogCommand.Execute(null);
    window.Close();
    Check(second.IsCloseConfirmation, "取消退出后必须重新确认");
    second.DiscardAndCloseCommand.Execute(null);
    Wait(Task.CompletedTask);
    last.DiscardAndCloseCommand.Execute(null);
    Wait(Task.CompletedTask);
    Check(!window.IsVisible, "已逐份确认后无法退出");

    // 文件 URI 中的空格和中文需要解码。损坏或丢失的成员不应把前一页签挪到自己的目录。
    var localPath = Path.Combine(temp.FullName, "模型 2.json");
    File.Copy(Path.Combine(temp.FullName, "second.mdl.json"), localPath);
    picker.OpenPath = Path.Combine(temp.FullName, "test.sws");
    File.WriteAllText(picker.OpenPath, $"""
        <Workspace><Local Name="Test">
          <Folder Name="one"><Model URL="{new Uri(localPath).AbsoluteUri}" Selected="Yes"/></Folder>
          <Folder Name="two"><Model URL="first.mdl.json"/><Model URL="missing.json"/></Folder>
          <Model URL="third.mdl.json"/>
        </Local></Workspace>
        """);
    var restored = WorkbenchViewModel.CreateWorkspace(picker, null);
    Wait(restored.ActiveDocument!.OpenWorkspaceSwsCommand.ExecuteAsync(null));
    var selected = restored.ActiveDocument!;
    Check(restored.Documents.Count == 2 && selected.DocumentDisplayName == "second" &&
        restored.GetFolderPath(restored.GetDocumentFolderId(selected.CurrentDocument.Id)) == "one",
        "工作空间未恢复正确的活动文档和目录");
    Check(selected.IsFileMessageOpen && selected.FileMessageText.Contains("first.mdl.json")
        && selected.FileMessageText.Contains("missing.json"), "未列出工作空间中损坏和丢失的成员");
    selected.CancelFileDialogCommand.Execute(null);
    selected.OpenCheckModelCommand.Execute(null);
    Check(!selected.CheckRules[0].IsEnabled, "重开后未恢复保存的检查规则");
    selected.CancelCheckModelCommand.Execute(null);
    selected.NewBlankModelCommand.Execute(null);
    Wait(restored.ActiveDocument!.SaveWorkspaceSwsCommand.ExecuteAsync(null));
    var manifest = new SwsWorkspaceSerializer().Deserialize(File.ReadAllText(Path.Combine(temp.FullName, "Modelyx.sws")));
    Check(manifest.Models.Count == 2 && manifest.Models.All(item => File.Exists(item.FilePath)),
        "工作空间清单为从未保存的页签虚构了路径");
    Console.WriteLine("Save All OK");
}
finally
{
    temp.Delete(recursive: true);
}

/// <summary>仅向脚本专用临时目录写入，模拟文件选择器的取消、失败和异步等待。</summary>
sealed class SavePicker(string folder) : IWorkbenchPlatformService
{
    public int Count;
    public int CancelAt;
    public bool Fail;
    public TaskCompletionSource? Pause;
    public string? OpenPath;

    /// <inheritdoc/>
    public async Task<(string FileName, string? LocalPath)?> SaveTextFileAsync(
        string title, string suggestedFileName, string defaultExtension, string content)
    {
        if (++Count == CancelAt) return null;
        if (Fail) throw new IOException("test failure");
        if (Pause != null) await Pause.Task;
        var path = Path.Combine(folder, Path.GetFileName(suggestedFileName));
        File.WriteAllText(path, content);
        return (suggestedFileName, path);
    }

    /// <inheritdoc/>
    public Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(string title, IReadOnlyList<string> patterns)
        => Task.FromResult<(string, string?, string)?>(OpenPath == null ? null :
            (Path.GetFileName(OpenPath), OpenPath, File.ReadAllText(OpenPath)));

    /// <inheritdoc/>
    public Task<string?> SaveBinaryFileAsync(string title, string suggestedFileName, string defaultExtension, string mediaType, byte[] content)
        => throw new NotSupportedException();

    /// <inheritdoc/>
    public Task<bool> CopyToClipboardAsync(string text) => Task.FromResult(false);

    /// <inheritdoc/>
    public Task SetDarkModeAsync(bool isDarkMode) => Task.CompletedTask;
}
