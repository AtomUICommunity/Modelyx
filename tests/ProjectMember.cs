#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
#:package Avalonia.Headless@12.2.2
#:property PublishAot=false
// dotnet run --file tests/ProjectMember.cs
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Domain.Shared;
using Modeling.ModelXml.Export;
using Modeling.ModelXml.Parsing;
using Modeling.Persistence.Serialization;
using Modeling.Workbench.Bootstrap;
using Modeling.Workbench.Localization;
using Modeling.Workbench.Services;
using Modeling.Workbench.ViewModels;
using Modeling.Workbench.Views;

static void Check(bool condition, string reason)
{
    if (!condition) throw new InvalidOperationException(reason);
}

static void Wait(Task task)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    while (!task.IsCompleted)
    {
        Dispatcher.UIThread.RunJobs();
        timeout.Token.ThrowIfCancellationRequested();
        Thread.Sleep(5);
    }
    task.GetAwaiter().GetResult();
    Dispatcher.UIThread.RunJobs();
}

AppBuilder.Configure(() => new Modeling.Workbench.App())
    .UseHeadless(new AvaloniaHeadlessPlatformOptions()).ConfigureAtomUIWorkbench().SetupWithoutStarting();
var temp = Directory.CreateTempSubdirectory("Modelyx-project-");
string project = Path.Combine(temp.FullName, "HISDB.prj");
string cdm = Path.Combine(temp.FullName, "HC.cdm");
string pdm = Path.Combine(temp.FullName, "HC.pdm");
try
{
    if (args.Length == 1)
    {
        foreach (var file in new[] { project, cdm, pdm })
            File.Copy(Path.Combine(args[0], Path.GetFileName(file)), file);
    }
    else
    {
        File.WriteAllText(project, """
            <Model xmlns:o="object" xmlns:c="collection" xmlns:a="attribute">
              <o:Project Id="o2"><a:Name>HISDB</a:Name><c:Folders><o:ProjectFolder Id="o3">
                <a:Name>NEW</a:Name><c:ModelsAndFiles>
                <o:ModelDocument Id="o4"><a:Name>DICT</a:Name><a:Location>DICT.cdm</a:Location></o:ModelDocument>
                </c:ModelsAndFiles></o:ProjectFolder></c:Folders></o:Project>
            </Model>
            """);
        File.WriteAllText(cdm, """
            <?PowerDesigner Type="{1E597170-9350-11D1-AB3C-0020AF71E433}" signature="CDM_DATA_MODEL_XML"?>
            <Model xmlns:o="object" xmlns:a="attribute"><o:Model Id="o1"><a:Name>HC</a:Name>
            <a:ObjectID>00000000-0000-0000-0000-000000000001</a:ObjectID></o:Model></Model>
            """);
        File.WriteAllText(pdm, """<Model xmlns:o="object" xmlns:a="attribute"><o:Model Id="o1"><a:Name>HC</a:Name></o:Model></Model>""");
    }
    var original = File.ReadAllBytes(cdm);
    var before = File.ReadAllBytes(project);
    new FileInfo(project).IsReadOnly = true;
    var picker = new ProjectPicker();
    WorkbenchViewModel OpenProject()
    {
        var workspace = WorkbenchViewModel.CreateWorkspace(picker, null);
        workspace.InitializeAppearance(() => """{"Completed":true}""", _ => { });
        picker.FilePath = project;
        Wait(workspace.ActiveDocument!.OpenJsonModelCommand.ExecuteAsync(null));
        return workspace.ActiveDocument!;
    }
    var vm = OpenProject();
    BrowserTreeNodeViewModel Root() => vm.WorkspaceExplorerRoots.Single().Children.Single(n => n.ObjectId == vm.CurrentDocument.Id);
    BrowserTreeNodeViewModel Folder() => Root().Children.Single(n => n.Category == "ProjectFolder" && n.Title == "NEW");
    int count = vm.CurrentDocument.ProjectDocuments.Count;
    var view = new WorkspaceView { DataContext = vm.Workspace };
    var window = new Window { Content = view, Width = 1480, Height = 920 };
    window.Show();
    Wait(Task.CompletedTask);
    window.UpdateLayout();
    var row = view.GetVisualDescendants().OfType<Grid>().Single(g => g.DataContext == Folder() && g.ContextMenu != null);
    row.ContextMenu!.Open(row);
    Wait(Task.CompletedTask);
    var add = row.ContextMenu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, UiText.Get("AddProjectMember")));
    Check(add.IsVisible && add.IsEnabled && add.Command == vm.AddProjectMemberCommand && add.CommandParameter == Folder(), "项目目录右键菜单不可用");
    picker.FilePath = cdm;
    add.Command!.Execute(add.CommandParameter);
    row.ContextMenu.Close();
    Wait(vm.AddProjectMemberCommand.ExecutionTask!);
    Check(vm.HasUnsavedChanges && vm.CurrentDocument.ProjectDocuments.Count == count + 1, vm.FileMessageText);
    Check(Folder().Children.Any(n => n.Title == "HC" && n.BadgeText == "CDM"), "未出现在 NEW");
    Check(vm.CurrentDocument.Diagrams.First().NodeSymbols.Count == count + 1, "项目图未更新");
    Wait(vm.AddProjectMemberCommand.ExecuteAsync(Root()));
    vm.UndoCommand.Execute(null);
    Check(vm.CurrentDocument.ProjectDocuments.Count == count, "重复添加或撤销失败");
    vm.RedoCommand.Execute(null);
    Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
    Check(vm.HasUnsavedChanges && vm.IsFileMessageOpen && vm.FileMessageText.Contains("HISDB.prj")
        && File.ReadAllBytes(project).SequenceEqual(before), "只读项目保存失败时应保留编辑和原文件");
    vm.CancelFileDialogCommand.Execute(null);
    new FileInfo(project).IsReadOnly = false;
    Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
    Check(!vm.HasUnsavedChanges, vm.FileMessageText);
    picker.FilePath = pdm;
    Wait(vm.AddProjectMemberCommand.ExecuteAsync(Root()));
    Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
    Check(!vm.HasUnsavedChanges, vm.FileMessageText);
    window.Close();
    vm = OpenProject();
    Check(vm.CurrentDocument.ProjectDocuments.Count == count + 2, "同名 CDM 和 PDM 应可分别添加");
    var item = vm.CurrentDocument.ProjectDocuments.Single(i => i.Location == "file:///%[PRJ_ROOT_DIR]%/HC.cdm");
    Check(item.FolderPath.SequenceEqual(["NEW"]) && item.ModelId != null && item.ModelClassId == "1E597170-9350-11D1-AB3C-0020AF71E433", "项目成员信息丢失");
    Check(Root().Children.Any(n => n.BadgeText == "PDM" && n.ProjectLocation!.EndsWith("/HC.pdm")), "根目录添加失败");
    picker.FilePath = null;
    Wait(vm.OpenProjectMemberCommand.ExecuteAsync(Folder().Children.Single(n => n.ObjectId == item.Id)));
    Check(vm.Workspace.ActiveDocument!.CurrentDocument.Kind == ModelKind.Conceptual && vm.Workspace.ActiveDocument.CurrentDocument.Id == item.ModelId, "无法按引用打开模型");

    // 同名文件放在不同目录中，修改引用时旧页签应脱离工程，保留尚未保存的编辑。
    var first = vm.Workspace.ActiveDocument!;
    var draft = first.CurrentDocument.Clone();
    draft.DisplayName = "未保存的 HC";
    first.ApplyAutomationChanges(draft);
    const string nextLocation = "Archive/HC.cdm";
    Directory.CreateDirectory(Path.Combine(temp.FullName, "Archive"));
    File.WriteAllText(Path.Combine(temp.FullName, nextLocation), """
        <Model xmlns:o="object" xmlns:a="attribute"><o:Model Id="o1"><a:Name>Archive</a:Name>
        <a:ObjectID>00000000-0000-0000-0000-000000000002</a:ObjectID></o:Model></Model>
        """);
    var oldRow = Folder().Children.Single(n => n.ProjectLocation == item.Location);
    vm.OpenBrowserPropertiesCommand.Execute(oldRow);
    var editor = (ExtendedObjectPropertiesViewModel)vm.ObjectProperties!;
    editor.FindField("Location").Value = nextLocation;
    editor.AcceptCommand.Execute(null);
    Check(!editor.HasError && Folder().Children.Any(n => n.ProjectLocation == nextLocation && n.Category == "ProjectDocument"),
        "改址后原模型仍挂在项目成员位置");
    Wait(vm.OpenProjectMemberCommand.ExecuteAsync(oldRow));
    var second = vm.Workspace.ActiveDocument!;
    Check(second != first && second.CurrentDocument.DisplayName == "Archive" && first.HasUnsavedChanges, "改址后复用了旧会话或丢失编辑");
    Check(second.GetAutomationDirectory() == temp.FullName, "新成员未关联工程目录");
    vm.UndoCommand.Execute(null);
    Wait(vm.OpenProjectMemberCommand.ExecuteAsync(Folder().Children.Single(n => n.ProjectLocation == item.Location)));
    Check(vm.Workspace.ActiveDocument == first && first.CurrentDocument.DisplayName == draft.DisplayName
        && second.GetAutomationDirectory() == Path.Combine(temp.FullName, "Archive"), "撤销改址后未恢复旧页签或未解除新关联");
    vm.RedoCommand.Execute(null);
    Wait(vm.OpenProjectMemberCommand.ExecuteAsync(Folder().Children.Single(n => n.ProjectLocation == nextLocation)));
    Check(vm.Workspace.ActiveDocument == second && vm.Workspace.Documents.Count == 3, "重做改址没有复用新页签");
    vm.UndoCommand.Execute(null);

    // 重开 JSON 后不再有原 XML 底稿。相同目录名只能在各自的父目录下复用，跨目录依赖要绑定正确的对象。
    var snapshot = vm.CurrentDocument.Clone();
    var source = snapshot.ProjectDocuments.Single(i => i.Id == item.Id);
    var target = snapshot.ProjectDocuments.Single(i => i.Location == "file:///%[PRJ_ROOT_DIR]%/HC.pdm");
    source.FolderPath = ["业务", "共享"];
    target.FolderPath = ["研发", "共享"];
    snapshot.ProjectDocuments.Add(new() { Name = "逻辑模型", Location = "LegacyModel", Kind = ModelKind.Logical });
    snapshot.ProjectDependencies.Add(new() { SourceDocumentId = source.Id, TargetDocumentId = target.Id, DependencyType = "生成" });
    var serializer = new JsonDocumentSerializer();
    var reopened = serializer.DeserializeFromJson(serializer.SerializeToJson(snapshot)).Document!;
    var xml = new MultiFormatXmlExporter().ExportPrjXml(reopened);
    var imported = new MultiModelXmlImporter().ImportFromXml(xml, "RoundTrip.prj").Document!;
    var exportedSource = imported.ProjectDocuments.Single(i => i.Location == source.Location);
    var exportedTarget = imported.ProjectDocuments.Single(i => i.Location == target.Location);
    Check(exportedSource.FolderPath.SequenceEqual(source.FolderPath) && exportedTarget.FolderPath.SequenceEqual(target.FolderPath)
        && exportedSource.SourceObjectId == source.SourceObjectId && exportedSource.ModelId == source.ModelId
        && exportedSource.ModelClassId == source.ModelClassId, "JSON 重开后导出 PRJ 丢失目录或模型标识");
    Check(imported.ProjectDependencies.Any(link => link.SourceDocumentId == exportedSource.Id
        && link.TargetDocumentId == exportedTarget.Id && link.DependencyType == "生成"), "跨目录依赖丢失或端点错误");
    Check(imported.ProjectDocuments.Any(i => i.Location == "LegacyModel" && i.Kind == ModelKind.Logical
        && i.FolderPath.Length == 0), "根目录无后缀成员的登记类型丢失");
    Check(File.ReadAllBytes(cdm).SequenceEqual(original), "源模型被改写");
    Console.WriteLine($"PRJ OK: {count} -> {count + 1} (NEW/HC.cdm) -> {count + 2} (+HC.pdm), reopen OK");
}
finally
{
    foreach (var file in temp.GetFiles()) file.IsReadOnly = false;
    temp.Delete(true);
}

/// <summary>模拟桌面文件选择，保存使用真实的项目副本。</summary>
sealed class ProjectPicker : IWorkbenchPlatformService
{
    public string? FilePath;
    public Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(string title, IReadOnlyList<string> patterns)
        => Task.FromResult<(string, string?, string)?>(FilePath == null ? null : (Path.GetFileName(FilePath), FilePath, File.ReadAllText(FilePath)));
    public Task<(string FileName, string? LocalPath)?> SaveTextFileAsync(string title, string suggestedFileName, string defaultExtension, string content)
        => throw new NotSupportedException();
    public Task<string?> SaveBinaryFileAsync(string title, string suggestedFileName, string defaultExtension, string mediaType, byte[] content)
        => throw new NotSupportedException();
    public Task<bool> CopyToClipboardAsync(string text) => Task.FromResult(false);
    public Task SetDarkModeAsync(bool isDarkMode) => Task.CompletedTask;
}
