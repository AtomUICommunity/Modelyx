#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
#:package Avalonia.Headless@12.2.2
#:property PublishAot=false
// dotnet run --file tests/DiagramOrder.cs  （可传入 ldm、pdm 或 CDM 路径，仅在临时副本上保存）
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Workbench.Bootstrap;
using Modeling.Workbench.Services;
using Modeling.Workbench.ViewModels;
using Modeling.Workbench.Views;

static void Check(bool condition, string reason)
{
    if (!condition) throw new InvalidOperationException(reason);
}

static void Wait(Task task)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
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
var temp = Directory.CreateTempSubdirectory("Modelyx-diagrams-");
var kind = args.FirstOrDefault() switch { "pdm" => "Physical", "ldm" => "Logical", _ => "Conceptual" };
var file = Path.Combine(temp.FullName, $"Order.{char.ToLowerInvariant(kind[0])}dm");
try
{
    File.WriteAllText(file, args.Length > 0 && kind == "Conceptual" ? File.ReadAllText(args[0]) : """
        <Model xmlns:o="object" xmlns:c="collection" xmlns:a="attribute">
        <o:RootObject Id="o1"><c:Children>
        <o:Model Id="o2"><a:ObjectID>11111111-1111-1111-1111-111111111111</a:ObjectID><a:Name>Order</a:Name>
        <c:DefaultDiagram><o:ConceptualDiagram Ref="o3"/></c:DefaultDiagram>
        <c:ConceptualDiagrams>
        <o:ConceptualDiagram Id="o3"><a:ObjectID>00000000-0000-0000-0000-000000000003</a:ObjectID><a:Name>02</a:Name></o:ConceptualDiagram>
        <o:ConceptualDiagram Id="o4"><a:ObjectID>00000000-0000-0000-0000-000000000004</a:ObjectID><a:Name>01</a:Name></o:ConceptualDiagram>
        <o:ConceptualDiagram Id="o5"><a:ObjectID>00000000-0000-0000-0000-000000000005</a:ObjectID><a:Name>03</a:Name></o:ConceptualDiagram>
        </c:ConceptualDiagrams></o:Model></c:Children></o:RootObject></Model>
        """.Replace("ConceptualDiagram", kind + "Diagram"));

    WorkbenchViewModel Open()
    {
        var workspace = WorkbenchViewModel.CreateWorkspace(new DiagramPicker(file), null);
        workspace.InitializeAppearance(() => """{"Completed":true}""", _ => { });
        Wait(workspace.ActiveDocument!.OpenJsonModelCommand.ExecuteAsync(null));
        return workspace.ActiveDocument!;
    }
    var vm = Open();
    var view = new WorkspaceView { DataContext = vm.Workspace };
    var window = new Window { Content = view, Width = 1480, Height = 920 };
    window.Show();
    void Refresh()
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
    Refresh();
    var ids = vm.CurrentDocument.Diagrams.Select(d => d.Id).ToArray();
    Check(ids.Length >= 3 && ids[0] == vm.ActiveDiagramId, "测试需要三张以上图纸，默认图纸在首行");
    Point Row(int index, double fraction)
    {
        Refresh();
        var control = view.GetVisualDescendants().OfType<TreeViewItem>()
            .Single(item => item.DataContext is BrowserTreeNodeViewModel { Category: "ModelDiagram" } node
                && node.ObjectId.EndsWith("|" + ids[index]));
        return control.TranslatePoint(new Point(control.Bounds.Width * .6, control.Bounds.Height * fraction), window)!.Value;
    }
    void Drag(int source, int target, double fraction, bool cancel = false)
    {
        var from = Row(source, .5);
        var to = Row(target, fraction);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Refresh();
        Check(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DiagramInsertLine").IsVisible, "拖动时缺少插入线");
        if (cancel)
        {
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        }
        window.MouseUp(to, MouseButton.Left);
        Refresh();
    }
    void Expect(string[] order)
    {
        Check(vm.CurrentDocument.Diagrams.Select(d => d.Id).SequenceEqual(order), "模型图纸顺序不正确");
        Check(vm.Diagrams.Select(d => d.Id).SequenceEqual(order), "图纸下拉框未同步");
        Check(vm.WorkspaceExplorerRoots.Single().Children.Single().Children.Where(n => n.Category == "ModelDiagram")
            .Select(n => n.ObjectId).SequenceEqual(order.Select(id => vm.CurrentDocument.Id + "|" + id)), "对象树顺序不正确");
        Check(vm.CurrentDocument.DefaultDiagramId == ids[0], "默认图纸被改变");
    }

    var point = Row(2, .5);
    window.MouseDown(point, MouseButton.Left);
    window.MouseUp(point, MouseButton.Left);
    Refresh();
    Check(vm.ActiveDiagramId == ids[2], "单击未切换到指定图纸");
    Drag(1, 0, .25, true);
    Check(!vm.CanUndo, "取消拖动不应产生撤销记录");
    Drag(1, 0, .75);
    Check(!vm.CanUndo, "原位放下不应产生撤销记录");
    Drag(1, 0, .25);
    string[] reordered = [ids[1], ids[0], .. ids.Skip(2)];
    Expect(reordered);
    Check(vm.ActiveDiagramId == ids[2], "拖动改变了正在编辑的图纸");
    vm.UndoCommand.Execute(null);
    Expect(ids);
    vm.RedoCommand.Execute(null);
    Expect(reordered);
    Drag(1, 0, .75);
    Expect(ids);
    vm.UndoCommand.Execute(null);
    Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
    Check(!vm.HasUnsavedChanges, vm.FileMessageText);
    window.Close();
    vm = Open();
    Expect(reordered);
    Check(vm.ActiveDiagramId == ids[0], "重新打开时没有定位原默认图纸");
    Console.WriteLine($"{kind} diagram order OK ({ids.Length} diagrams)");
}
finally
{
    File.Delete(file);
    temp.Delete();
}

/// <summary>只对临时目录中的测试副本提供读写路径。</summary>
sealed class DiagramPicker(string file) : IWorkbenchPlatformService
{
    public Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(string title, IReadOnlyList<string> patterns)
        => Task.FromResult<(string, string?, string)?>((Path.GetFileName(file), file, File.ReadAllText(file)));
    public Task<(string FileName, string? LocalPath)?> SaveTextFileAsync(string title, string suggestedFileName, string defaultExtension, string content)
        => throw new NotSupportedException();
    public Task<string?> SaveBinaryFileAsync(string title, string suggestedFileName, string defaultExtension, string mediaType, byte[] content)
        => throw new NotSupportedException();
    public Task<bool> CopyToClipboardAsync(string text) => Task.FromResult(false);
    public Task SetDarkModeAsync(bool isDarkMode) => Task.CompletedTask;
}
