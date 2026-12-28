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
using System.Xml.Linq;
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
    void Expect(string[] order, string? expectedDefault = null)
    {
        Check(vm.CurrentDocument.Diagrams.Select(d => d.Id).SequenceEqual(order), "模型图纸顺序不正确");
        Check(vm.Diagrams.Select(d => d.Id).SequenceEqual(order), "图纸下拉框未同步");
        Check(vm.WorkspaceExplorerRoots.Single().Children.Single().Children.Where(n => n.Category == "ModelDiagram")
            .Select(n => n.ObjectId).SequenceEqual(order.Select(id => vm.CurrentDocument.Id + "|" + id)), "对象树顺序不正确");
        Check(vm.CurrentDocument.DefaultDiagramId == (expectedDefault ?? ids[0]), "默认图纸不正确");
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
    Check(vm.IsActiveDiagramDefault && !vm.SetDefaultDiagramCommand.CanExecute(null), "已有默认图纸时应禁用重复设置");
    vm.SelectedDiagramTab = vm.Diagrams.Single(d => d.Id == ids[2]);
    vm.CurrentUserRole = "Reviewer";
    Check(!vm.SetDefaultDiagramCommand.CanExecute(null), "只读角色可修改默认图纸");
    vm.SetDefaultDiagramCommand.Execute(null);
    Check(!vm.CanUndo && !vm.HasUnsavedChanges, "只读操作产生了编辑记录");
    vm.CurrentUserRole = "Architect";
    Check(vm.SetDefaultDiagramCommand.CanExecute(null), "切换到另一张图纸后不能设为默认");
    vm.SetDefaultDiagramCommand.Execute(null);
    vm.SetDefaultDiagramCommand.Execute(null);
    Expect(reordered, ids[2]);
    Check(vm.IsActiveDiagramDefault && vm.HasUnsavedChanges, "指定默认图纸后状态未更新");
    vm.UndoCommand.Execute(null);
    Expect(reordered);
    Check(!vm.HasUnsavedChanges && vm.ActiveDiagramId == ids[2], "撤销指定默认图纸不应切换画布或留下多余历史");
    vm.RedoCommand.Execute(null);
    Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
    Check(!vm.HasUnsavedChanges, vm.FileMessageText);
    vm = Open();
    Expect(reordered, ids[2]);
    Check(vm.ActiveDiagramId == ids[2], "重新打开后未展示新默认图纸");

    // 外部提供的 CDM 可能包含其他对象对图纸的引用，删除和改写 XML 仅使用脚本内置样本。
    if (args.Length == 0 || kind != "Conceptual")
    {
        var deleted = vm.WorkspaceExplorerRoots.Single().Children.Single().Children.Single(n =>
            n.Category == "ModelDiagram" && n.ObjectId.EndsWith("|" + ids[2]));
        string[] remaining = [ids[1], ids[0]];
        vm.DeleteActiveDiagramCommand.Execute(null);
        Expect(remaining, ids[1]);
        vm.DeleteBrowserNodeCommand.Execute(deleted);
        Expect(remaining, ids[1]);
        vm.UndoCommand.Execute(null);
        Expect(reordered, ids[2]);
        Check(!vm.HasUnsavedChanges, "删除图纸及修复默认引用必须能一次撤销");
        vm.RedoCommand.Execute(null);
        Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
        Check(!vm.HasUnsavedChanges, vm.FileMessageText);
        vm = Open();
        Expect(remaining, ids[1]);
        Check(vm.ActiveDiagramId == ids[1], "删除默认图纸后未定位存留图纸");

        var legacy = XDocument.Load(file);
        legacy.Descendants(XName.Get("DefaultDiagram", "collection")).Single().Remove();
        legacy.Save(file);
        vm = Open();
        Check(vm.CurrentDocument.DefaultDiagramId is null && vm.ActiveDiagramId == ids[1], "旧模型应按顺序打开首图");
        vm.SetDefaultDiagramCommand.Execute(null);
        Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
        Check(!vm.HasUnsavedChanges && Open().CurrentDocument.DefaultDiagramId == ids[1], "显式指定首张图纸未写入旧模型");
        vm.UndoCommand.Execute(null);
        Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
        Check(!vm.HasUnsavedChanges && Open().CurrentDocument.DefaultDiagramId is null, "撤销首次设置后未清除原生默认引用");

        // 早期 XML 仅靠文件内的 Id 引用图纸，没有跨文件的 ObjectID。
        var sheets = legacy.Descendants(XName.Get(kind + "Diagrams", "collection")).Single();
        sheets.Elements().Elements(XName.Get("ObjectID", "attribute")).Remove();
        legacy.Save(file);
        vm = Open();
        vm.SelectedDiagramTab = vm.Diagrams.Last();
        vm.SetDefaultDiagramCommand.Execute(null);
        Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
        Check(!vm.HasUnsavedChanges, vm.FileMessageText);
        vm = Open();
        Check(vm.IsActiveDiagramDefault && vm.ActiveDiagramId == vm.Diagrams.Last().Id, "默认引用未指向旧图纸的 XML Id");

        // 只有模型定义时，打开会自动生成总图。保存默认引用还需补上这张图纸的原生定义。
        sheets.Remove();
        legacy.Save(file);
        vm = Open();
        vm.SetDefaultDiagramCommand.Execute(null);
        Wait(vm.SaveJsonModelCommand.ExecuteAsync(null));
        Check(!vm.HasUnsavedChanges && Open().IsActiveDiagramDefault, "缺少原始图纸定义时默认图纸无法写回");
        vm.AddBpmDiagramCommand.Execute(null);
        Check(!vm.SupportsDefaultDiagram && !vm.SetDefaultDiagramCommand.CanExecute(null), "跨类型图纸不能作为原生 ER 模型默认图");
    }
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
