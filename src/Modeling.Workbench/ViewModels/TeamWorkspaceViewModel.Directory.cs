using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.ProjectModel;
using Modeling.Persistence.Repository.Collaboration;
using Modeling.Workbench.Services;
using Modeling.Workbench.Services.Collaboration;

namespace Modeling.Workbench.ViewModels;

public sealed partial class TeamWorkspaceViewModel
{
    private ISelectedProjectDirectory? _importDirectory;

    /// <summary>展示从服务器文件路径投影出的目录树。</summary>
    [ObservableProperty] private IReadOnlyList<SharedDirectoryNode> _directoryRoots = [];

    /// <summary>选中目录时禁用文件操作，选中文件时绑定该模型的稳定标识。</summary>
    [ObservableProperty] private SharedDirectoryNode? _selectedNode;

    /// <summary>首次提交可设置包含文件名的团队目录位置。</summary>
    [ObservableProperty] private string _commitPath = "";

    /// <summary>仅在新建文件时允许分配目录位置。</summary>
    [ObservableProperty] private bool _canSetCommitPath;

    /// <summary>即将导入的文件清单，供用户在上传前确认。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasImport))] private IReadOnlyList<string> _importPaths = [];

    /// <summary>是否有等待确认的本地文件。</summary>
    public bool HasImport => ImportPaths.Count > 0;

    /// <summary>文件列表变化时重建目录树，路径仅供显示和引用解析使用。</summary>
    partial void OnModelsChanged(IReadOnlyList<SharedModelSummary> value) => DirectoryRoots = SharedDirectoryNode.Build(value);

    /// <summary>同步打开和查询历史所使用的文件。</summary>
    partial void OnSelectedNodeChanged(SharedDirectoryNode? value) => SelectedModel = value?.Model;

    /// <summary>读取用户选择目录的文件名，只在确认后解析及提交内容。</summary>
    [RelayCommand]
    private Task PickImportAsync() => RunAsync(async _ =>
    {
        CancelImport();
        if (workspace.ActiveDocument is not { } host) return;
        _importDirectory = await host.PickSharedDirectoryAsync();
        if (_importDirectory is null) return;
        ImportPaths = _importDirectory.FilePaths.Where(WorkbenchViewModel.IsSharedFile).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (!HasImport)
        {
            CancelImport();
            Status = "所选目录没有受支持的模型文件。";
        }
    });

    /// <summary>将已确认的目录逐文件作为首版提交，保留层级，已存在的文件跳过，失败项可重试。</summary>
    [RelayCommand]
    private Task ImportAsync() => RunAsync(async client =>
    {
        if (_importDirectory is not { } directory || workspace.ActiveDocument is not { } host) return;
        var existing = (await client.ModelsAsync()).Select(model => model.RelativePath).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> skipped = [];
        int added = 0;
        foreach (var path in ImportPaths)
        {
            if (existing.Contains(path)) { skipped.Add($"{path}（已存在）"); continue; }
            try
            {
                string? json = host.ReadSharedFile(path, await directory.ReadTextAsync(path));
                if (json is null) { skipped.Add($"{path}（无法解析）"); continue; }
                await client.CommitAsync(Guid.NewGuid().ToString("N"), new(0, "导入工程目录", json, path));
                added++;
            }
            catch (TeamApiException error) when ((int)error.StatusCode is 400 or 409)
            {
                skipped.Add($"{path}（{error.Message}）");
            }
        }
        CancelImport();
        await RefreshDirectoryAsync(client);
        Status = $"已导入 {added} 个模型文件。" + (skipped.Count == 0 ? "" : $"跳过 {skipped.Count} 个：{string.Join("、", skipped)}");
    });

    /// <summary>释放目录读取授权，切换团队或关闭窗口后不会继续上传。</summary>
    [RelayCommand]
    private void CancelImport()
    {
        _importDirectory?.Dispose();
        _importDirectory = null;
        ImportPaths = [];
    }

    /// <summary>从 PRJ 成员条目打开同一团队目录中的真实文件，拒绝退回本机同名文件。</summary>
    /// <param name="project">已连接当前团队的工程页签。</param>
    /// <param name="member">发起请求时的工程成员，保留原始位置用于页签关联。</param>
    /// <param name="location">解码后的成员路径，用于匹配团队目录中的文件。</param>
    /// <returns>读取成员并刷新工程树的任务。</returns>
    /// <exception cref="InvalidOperationException">未连接所属团队、缺少目录位置或找不到成员。</exception>
    internal async Task OpenProjectReferenceAsync(WorkbenchViewModel project, ProjectDocumentItem member, string location)
    {
        if (IsBusy || !IsSignedIn || _client is not { } client || project.SharedOrigin != Origin)
            throw new InvalidOperationException("请先连接此工程所属的团队工作区。");
        if (project.SharedRelativePath is not { } projectPath)
            throw new InvalidOperationException("该工程没有目录位置，请通过导入工程目录保留成员引用。");
        IsBusy = true;
        try
        {
            var files = await client.ModelsAsync();
            var paths = new ProjectDirectoryPaths(files.Select(file => file.RelativePath).OfType<string>());
            string? path = paths.ResolveMember(projectPath, location);
            var file = path is null ? null : files.FirstOrDefault(item => item.RelativePath == path);
            if (file is null) throw new InvalidOperationException($"团队目录中找不到成员 {location}。");
            var opened = project.OpenSharedModel(await client.OpenAsync(file.Id), Origin);
            workspace.RegisterProjectMember(project, member, opened);
            workspace.NotifyStructureChanged();
        }
        finally { IsBusy = false; }
    }
}
