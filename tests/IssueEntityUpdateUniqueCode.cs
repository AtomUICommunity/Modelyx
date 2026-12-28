#:project ../src/Modeling.Workbench/Modeling.Workbench.csproj
#:package Avalonia.Headless@12.2.2
#:property PublishAot=false
// dotnet run --file tests/IssueEntityUpdateUniqueCode.cs
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Logical;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;
using Modeling.Updates;
using Modeling.Workbench.Bootstrap;
using Modeling.Workbench.Services;
using Modeling.Workbench.ViewModels;
using Modeling.Workbench.Views;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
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

var tempDir = Directory.CreateTempSubdirectory("Modelyx-verify-");
var fakePkg = Path.Combine(tempDir.FullName, "Modelyx-9.9.0-win-x64.msi");
File.WriteAllText(fakePkg, "fake-package");

try
{
    var host = new AutoSaveHost(tempDir.FullName);
    var workspace = WorkbenchViewModel.CreateWorkspace(host, null);
    string? savedPref = null;
    workspace.InitializeAppearance(() => """{"Completed":true,"Theme":"ClassicCad"}""", json => savedPref = json);

    // 1. 验证全局代码唯一设置：旧配置默认开启，切换后可持久化和恢复。
    Check(workspace.EnforceUniqueCodes, "全局代码唯一设置应默认开启");
    workspace.ToggleEnforceUniqueCodesCommand.Execute(null);
    Check(!workspace.EnforceUniqueCodes && savedPref is not null, "关闭全局代码唯一应保存偏好");
    using (var parsed = JsonDocument.Parse(savedPref!))
    {
        Check(!parsed.RootElement.GetProperty("EnforceUniqueCodes").GetBoolean()
            && parsed.RootElement.GetProperty("HasUniqueCodeOption").GetBoolean(), "偏好 JSON 应记录全局代码唯一状态");
    }
    workspace.InitializeAppearance(() => savedPref, json => savedPref = json);
    Check(!workspace.EnforceUniqueCodes, "重新加载后应恢复已关闭的全局代码唯一设置");
    workspace.ToggleEnforceUniqueCodesCommand.Execute(null);
    Check(workspace.EnforceUniqueCodes, "重新开启全局代码唯一失败");

    // 2. 构建两个已打开的 CDM 模型，验证同模型与跨模型代码唯一 + 复用 + 实体属性弹窗新交互。
    WorkbenchViewModel CreateModel(string name, string kindQuery)
    {
        var active = workspace.ActiveDocument!;
        active.ShowNewModelCommand.Execute(null);
        active.NewModelName = name;
        active.NewModelSearchQuery = kindQuery;
        active.NewModelType = active.FilteredModelTypes.First();
        active.CreateNewModelCommand.Execute(null);
        return workspace.ActiveDocument!;
    }

    var cdmA = CreateModel("CDM_A", "CDM");
    var entityA1 = new ConceptualEntity { Code = "ORDER_A", DisplayName = "订单A" };
    var itemShared = new DataItem { Code = "USER_ID", DisplayName = "用户标识", LogicalType = LogicalDataType.NVarChar, RawDataType = "VA", Length = 64 };
    entityA1.Attributes.Add(new ConceptualAttribute { DataItemId = itemShared.Id, IsMandatory = true });
    var entityA2 = new ConceptualEntity { Code = "INVOICE_A", DisplayName = "发票A" };
    cdmA.CurrentDocument.DataItems.Add(itemShared);
    cdmA.CurrentDocument.ConceptualEntities.Add(entityA1);
    cdmA.CurrentDocument.ConceptualEntities.Add(entityA2);

    var cdmB = CreateModel("CDM_B", "CDM");
    var entityB1 = new ConceptualEntity { Code = "BILL_B", DisplayName = "账单B" };
    cdmB.CurrentDocument.ConceptualEntities.Add(entityB1);

    // 2a. 同模型跨实体直接手输重复代码 USER_ID -> 必须拦截并给出冲突一键复用候选。
    var vmA2 = new ConceptualEntityPropertiesViewModel(
        GetSession(cdmA), entityA2, null, () => { },
        [cdmB.CurrentDocument], () => workspace.EnforceUniqueCodes);
    vmA2.AddAttributeCommand.Execute(null);
    var added = vmA2.SelectedAttribute!;
    added.Name = "用户标识";
    Check(added.Code.StartsWith("Attribute_", StringComparison.OrdinalIgnoreCase), "输入中文业务名不应把英文物理代码覆盖成中文");
    added.Code = "USER_ID";
    added.SpecText = "128";
    Check(added.Length == "128", "行内规格列应同步更新长度");
    added.SpecText = "MAX";
    Check(added.IsMax, "行内规格列输入 MAX 应同步勾选 MAX");
    vmA2.ApplyCommand.Execute(null);
    Check(vmA2.HasError && added.HasValidationError && vmA2.HasConflictReusableItem,
        "开启全局代码唯一时，同模型跨实体手输重复代码应拦截并高亮且提供一键复用");

    // 一键改用复用引入后应顺利保存，且不产生重复数据项。
    vmA2.ReuseConflictItemCommand.Execute(null);
    vmA2.ApplyCommand.Execute(null);
    Check(!vmA2.HasError && cdmA.CurrentDocument.DataItems.Count(i => i.Code == "USER_ID") == 1,
        "一键复用后应绑定已有数据项并成功保存");

    // 2b. 跨模型（CDM_A -> CDM_B）手输重复代码 USER_ID -> 必须拦截；改用跨模型复用 -> 允许通过！
    var vmB1 = new ConceptualEntityPropertiesViewModel(
        GetSession(cdmB), entityB1, null, () => { },
        [cdmA.CurrentDocument], () => workspace.EnforceUniqueCodes);
    vmB1.AddAttributeCommand.Execute(null);
    vmB1.SelectedAttribute!.Name = "用户标识";
    vmB1.SelectedAttribute!.Code = "USER_ID";
    vmB1.ApplyCommand.Execute(null);
    Check(vmB1.HasError && vmB1.HasConflictReusableItem, "跨模型直接手输已有代码 USER_ID 必须拦截");

    // 验证实体属性新交互：未保存防误关保护 vs CancelCommand 直接关闭。
    vmB1.RequestCloseCommand.Execute(null);
    Check(vmB1.IsCloseConfirmOpen, "有未应用改动时点击关闭应展开防误关闭确认条");
    vmB1.KeepEditingCommand.Execute(null);
    Check(!vmB1.IsCloseConfirmOpen, "点击继续编辑应关闭确认条");

    // 展开全宽、复制行、过滤。
    vmB1.ToggleExpandCommand.Execute(null);
    Check(vmB1.IsExpanded && double.IsPositiveInfinity(vmB1.DialogMaxWidth), "展开全宽应放开弹窗最大尺寸");
    vmB1.DuplicateAttributeCommand.Execute(null);
    Check(vmB1.AttributeCount == 2, "复制行应新增一行");
    vmB1.RemoveAttributeCommand.Execute(null);

    // 改用跨模型复用引入 USER_ID 并应用成功！
    vmB1.RemoveAttributeCommand.Execute(null);
    var externalCandidate = vmB1.ReusableItems.Single(i => !i.IsLocal && i.Code == "USER_ID");
    vmB1.PickReusableItemCommand.Execute(externalCandidate);
    vmB1.ApplyCommand.Execute(null);
    Check(!vmB1.HasError && cdmB.CurrentDocument.DataItems.Any(i => i.Code == "USER_ID"),
        "通过跨模型复用引入的代码应允许保存");

    // 2c. 关闭全局代码唯一后，允许直接手输重复代码。
    workspace.ToggleEnforceUniqueCodesCommand.Execute(null);
    var entityB2 = new ConceptualEntity { Code = "BILL_B2", DisplayName = "账单B2" };
    cdmB.CurrentDocument.ConceptualEntities.Add(entityB2);
    var vmB2 = new ConceptualEntityPropertiesViewModel(
        GetSession(cdmB), entityB2, null, () => { },
        [cdmA.CurrentDocument], () => workspace.EnforceUniqueCodes);
    vmB2.AddAttributeCommand.Execute(null);
    vmB2.SelectedAttribute!.Name = "用户标识手工重复";
    vmB2.SelectedAttribute!.Code = "USER_ID";
    vmB2.ApplyCommand.Execute(null);
    Check(!vmB2.HasError, "关闭全局代码唯一后应允许直接录入重复代码");

    // 恢复开启全局代码唯一，并验证 LDM / PDM 同样遵循该规则。
    workspace.ToggleEnforceUniqueCodesCommand.Execute(null);
    var ldmA = CreateModel("LDM_A", "LDM");
    ldmA.CurrentDocument.LogicalEntities.Add(new LogicalEntity
    {
        Code = "L_A", DisplayName = "逻辑A",
        Attributes = [new LogicalAttribute { Code = "TENANT_CODE", DisplayName = "租户代码" }]
    });
    var ldmB = CreateModel("LDM_B", "LDM");
    var lEntityB = new LogicalEntity { Code = "L_B", DisplayName = "逻辑B" };
    ldmB.CurrentDocument.LogicalEntities.Add(lEntityB);
    var ldmVm = new LogicalEntityPropertiesViewModel(
        GetSession(ldmB), lEntityB, null, () => { },
        [ldmA.CurrentDocument], () => workspace.EnforceUniqueCodes);
    ldmVm.AddAttributeCommand.Execute(null);
    ldmVm.SelectedAttribute!.Code = "TENANT_CODE";
    ldmVm.SelectedAttribute!.Name = "租户代码";
    ldmVm.ApplyCommand.Execute(null);
    Check(ldmVm.HasError, "LDM 开启全局代码唯一时，跨模型手输重复属性代码应拦截");
    ldmVm.RemoveAttributeCommand.Execute(null);
    ldmVm.ReuseSource = ldmVm.ReusableAttributes.Single(i => !i.IsLocal && i.Code == "TENANT_CODE");
    ldmVm.ReuseAttributeCommand.Execute(null);
    ldmVm.ApplyCommand.Execute(null);
    Check(!ldmVm.HasError, "LDM 通过跨模型复用引入的属性应允许保存");

    // 3. 验证渲染与桌面更新非阻塞浮卡 + 未保存工程闭环。
    var window = new MainWindow { DataContext = workspace };
    window.Show();
    Dispatcher.UIThread.RunJobs();
    window.UpdateLayout();

    int installerCalls = 0;
    int closeCalls = 0;
    Func<UpdateExitReadiness> inspect = () => InvokeInternalResult<UpdateExitReadiness>(workspace, "InspectUpdateReadiness");
    Func<Task<bool>> saveAll = () => InvokeInternalResult<Task<bool>>(workspace, "SaveAllForUpdateAsync");
    Action<Action> confirmClose = cb => InvokeInternal(workspace, "ConfirmWindowClose", cb);
    InvokeInternal(
        workspace.Updates,
        "Initialize",
        tempDir.FullName,
        inspect,
        saveAll,
        confirmClose,
        (Action<WorkbenchViewModel>)(doc => workspace.ActiveDocument = doc),
        (Action)(() => closeCalls++),
        (Func<Uri, Task<bool>>)(_ => Task.FromResult(true)),
        (Func<string, Task<bool>>)(_ => Task.FromResult(true)),
        (Action<string, string>)((_, _) => installerCalls++));

    var release = new ReleaseInfo(new Version(9, 9, 0), new Uri("https://example.org/releases"),
        new ReleasePackage("Modelyx-9.9.0-win-x64.msi", new Uri("https://example.org/pkg.msi"), 1024, "ABC"));
    InvokeInternal(workspace.Updates, "SetDownloadedPackageForTest", release, fakePkg);
    workspace.Updates.IsOpen = true;
    Dispatcher.UIThread.RunJobs();
    window.UpdateLayout();

    // 3a. 更新浮卡打开时，工作台主视图绝不能被禁用！
    var workbenchView = window.GetVisualDescendants().OfType<WorkbenchView>().First();
    Check(workbenchView.IsEffectivelyEnabled, "更新浮卡打开期间背景工作台必须保持可操作（不得全屏锁死）");

    // 3b. 存在未保存工程时，点击重启安装必须展示具体阻塞项清单，绝不能静默无反应或提前启动安装器。
    workspace.Updates.InstallAndRestartCommand.Execute(null);
    Check(workspace.Updates.HasBlockingItems && workspace.Updates.BlockingItems.Count > 0 && installerCalls == 0,
        "有未保存工程时点击重启安装应列出阻塞文档，且绝不提前启动安装器");
    var firstBlocker = workspace.Updates.BlockingItems.First(b => b.Document is not null);
    workspace.Updates.JumpToBlockingItemCommand.Execute(firstBlocker);
    Check(workspace.ActiveDocument == firstBlocker.Document, "点击阻塞项应能直接跳转到对应未保存模型页签");

    // 3c. 收起到状态栏时，状态栏胶囊仍保持可见且缓存包不丢失。
    workspace.Updates.MinimizeCommand.Execute(null);
    Check(!workspace.Updates.IsOpen && workspace.Updates.ShowStatusPill && workspace.Updates.IsReadyToInstall,
        "收起更新卡片后应保留状态栏胶囊及已下载缓存");
    workspace.Updates.ToggleFromPillCommand.Execute(null);
    Check(workspace.Updates.IsOpen, "点击状态栏胶囊应重新展开更新浮卡");

    // 3d. 逐一确认关闭若用户中途取消，绝不能提前启动安装器！
    workspace.Updates.ConfirmCloseAndRestartCommand.Execute(null);
    Dispatcher.UIThread.RunJobs();
    Check(!workspace.Updates.IsOpen && workspace.ActiveDocument!.IsCloseConfirmation && installerCalls == 0,
        "逐一确认关闭应先收起浮卡并展示模型关闭询问，且不得提前启动安装器");
    workspace.ActiveDocument!.CancelFileDialogCommand.Execute(null);
    Dispatcher.UIThread.RunJobs();
    Check(installerCalls == 0 && closeCalls == 0, "用户取消关闭确认后不得启动安装器或退出窗口");

    // 3e. 一键「全部保存并重启安装」保存所有本地修改后，自动启动安装器并确认退出。
    workspace.Updates.ToggleFromPillCommand.Execute(null);
    Wait(workspace.Updates.SaveAllAndRestartCommand.ExecuteAsync(null));
    Check(workspace.Documents.All(d => !d.HasUnsavedChanges), "全部保存并重启安装应先保存全部未保存模型");
    Check(installerCalls == 1 && closeCalls == 1, $"保存全部后应精确启动一次安装器并关闭窗口（实际 installer={installerCalls}, close={closeCalls}）");

    InvokeInternal(window, "CloseConfirmed");
    Console.WriteLine("IssueEntityUpdateUniqueCode OK");
}
finally
{
    try { tempDir.Delete(true); } catch { }
}

static Modeling.Application.Sessions.DocumentSession GetSession(WorkbenchViewModel vm)
{
    var field = typeof(WorkbenchViewModel).GetField("_session", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
    return (Modeling.Application.Sessions.DocumentSession)field.GetValue(vm)!;
}

static void InvokeInternal(object target, string methodName, params object?[] args)
{
    var method = target.GetType()
        .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
        .Single(m => m.Name == methodName && m.GetParameters().Length == args.Length);
    method.Invoke(target, args);
}

static T InvokeInternalResult<T>(object target, string methodName, params object?[] args)
{
    var method = target.GetType()
        .GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
        .Single(m => m.Name == methodName && m.GetParameters().Length == args.Length);
    return (T)method.Invoke(target, args)!;
}

sealed class AutoSaveHost(string root) : IWorkbenchPlatformService
{
    private int _seq;
    public Task<bool> CopyToClipboardAsync(string text) => Task.FromResult(false);
    public Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(string title, IReadOnlyList<string> patterns)
        => Task.FromResult<(string, string?, string)?>(null);
    public Task<string?> SaveBinaryFileAsync(string title, string suggestedFileName, string defaultExtension, string mediaType, byte[] content)
        => Task.FromResult<string?>(null);
    public Task<(string FileName, string? LocalPath)?> SaveTextFileAsync(string title, string suggestedFileName, string defaultExtension, string content)
    {
        var fileName = $"{++_seq}-{Path.GetFileName(suggestedFileName)}";
        var path = Path.Combine(root, fileName);
        File.WriteAllText(path, content);
        return Task.FromResult<(string, string?)?>((fileName, path));
    }
    public Task SetDarkModeAsync(bool isDarkMode) => Task.CompletedTask;
}
