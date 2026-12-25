using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Shared;
using Modeling.Workbench.Services;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    private ISelectedProjectDirectory? _pendingProjectDirectory;
    private string? _directoryProjectSource;

    /// <summary>宿主可以一次授予本地工程目录的只读访问权限。</summary>
    public bool CanOpenProjectDirectory => _platformService.CanSelectProjectDirectory;

    /// <summary>所选目录包含多个 PRJ 时显示工程选择对话框。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsFileDialogOpen))]
    private bool _isProjectDirectorySelectionOpen;

    /// <summary>本次所选目录找到的 PRJ 路径，保留子目录以区分同名工程。</summary>
    [ObservableProperty] private IReadOnlyList<string> _directoryProjectPaths = [];

    /// <summary>用户准备打开的 PRJ 路径，未选择时为空。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedDirectoryProject))]
    private string? _selectedDirectoryProject;

    /// <summary>是否已选择本次目录中的一个 PRJ。</summary>
    public bool HasSelectedDirectoryProject => SelectedDirectoryProject is { } project && DirectoryProjectPaths.Contains(project);

    /// <summary>选择本地目录。仅有一个 PRJ 时直接打开，否则请用户指定入口文件。</summary>
    [RelayCommand]
    private async Task OpenProjectDirectoryAsync()
    {
        if (!CanOpenProjectDirectory || Workspace.IsOpeningProjectDirectory || IsProjectDirectorySelectionOpen) return;
        ISelectedProjectDirectory? directory = null;
        Workspace.IsOpeningProjectDirectory = true;
        try
        {
            directory = await _platformService.PickProjectDirectoryAsync();
            if (directory is null) return;

            string[] projects = directory.FilePaths.Where(path => path.EndsWith(".prj", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
            if (projects.Length == 0)
            {
                ShowFileError("打开工程目录", "所选目录及其子目录中没有 .prj 文件。");
                return;
            }

            if (projects.Length == 1)
            {
                await LoadDirectoryProjectAsync(directory, projects[0]);
                return;
            }

            // 选择工程期间保留文件句柄，确认与取消均由对话框负责释放。
            _pendingProjectDirectory = directory;
            directory = null;
            DirectoryProjectPaths = projects;
            IsProjectDirectorySelectionOpen = true;
        }
        catch (Exception ex) { ShowFileError("打开工程目录", ex.Message); }
        finally
        {
            directory?.Dispose();
            Workspace.IsOpeningProjectDirectory = false;
        }
    }

    /// <summary>打开用户在目录中选中的 PRJ，并在加载完成后释放目录选择权限。</summary>
    [RelayCommand]
    private async Task ConfirmDirectoryProjectAsync()
    {
        if (Workspace.IsOpeningProjectDirectory || _pendingProjectDirectory is not { } directory
            || !HasSelectedDirectoryProject || SelectedDirectoryProject is not { } path) return;
        _pendingProjectDirectory = null;
        CancelProjectDirectorySelection();
        Workspace.IsOpeningProjectDirectory = true;
        try { await LoadDirectoryProjectAsync(directory, path); }
        catch (Exception ex) { ShowFileError("打开工程目录", ex.Message); }
        finally
        {
            directory.Dispose();
            Workspace.IsOpeningProjectDirectory = false;
        }
    }

    /// <summary>清除尚未完成的 PRJ 选择并释放目录文件。</summary>
    private void CancelProjectDirectorySelection()
    {
        _pendingProjectDirectory?.Dispose();
        _pendingProjectDirectory = null;
        IsProjectDirectorySelectionOpen = false;
        SelectedDirectoryProject = null;
        DirectoryProjectPaths = [];
    }

    /// <summary>从所选范围读取工程及其成员，重复引用复用会话，报告无法读取的成员。</summary>
    /// <param name="directory">本次选择的本地目录读取范围。</param>
    /// <param name="entryPath">用户选中的入口 PRJ 相对路径。</param>
    private async Task LoadDirectoryProjectAsync(ISelectedProjectDirectory directory, string entryPath)
    {
        var project = OpenModelFile((Path.GetFileName(entryPath), null, await directory.ReadTextAsync(entryPath)));
        if (project is null) return;

        ProjectDirectoryPaths paths = new(directory.FilePaths);
        Dictionary<string, WorkbenchViewModel> loaded = new(StringComparer.Ordinal) { [entryPath] = project };
        Queue<(string Path, WorkbenchViewModel Session)> pending = new();
        List<string> skipped = [];
        pending.Enqueue((entryPath, project));
        while (pending.TryDequeue(out var item))
        {
            if (directory is DesktopProjectDirectory desktop)
                item.Session._directoryProjectSource = desktop.ProjectSourcePath(item.Path);
            foreach (var member in item.Session.CurrentDocument.ProjectDocuments)
            {
                string? path = paths.ResolveMember(item.Path, ProjectMemberLocation(member));
                if (path is null)
                {
                    skipped.Add($"{member.Name} · 所选目录中无匹配文件");
                    continue;
                }

                // 相同文件只解析一次。工程之间相互引用也通过同一映射终止。
                if (loaded.TryGetValue(path, out var opened))
                {
                    Workspace.ProjectMemberSessions[(item.Session, member.Id)] = opened;
                    continue;
                }

                if (!NativeExtensions.Contains(Path.GetExtension(path)) && !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    skipped.Add($"{member.Name} · 文件类型不支持");
                    continue;
                }

                try
                {
                    opened = item.Session.OpenModelFile((Path.GetFileName(path), null, await directory.ReadTextAsync(path)),
                        projectMemberId: member.Id, showErrors: false);
                    if (opened is not null)
                    {
                        loaded.Add(path, opened);
                        if (opened.CurrentDocument.Kind == ModelKind.Project) pending.Enqueue((path, opened));
                        continue;
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or System.Xml.XmlException)
                {
                    // 一个成员读取失败时，继续打开其余已授权文件。
                }

                skipped.Add($"{member.Name} · 读取或解析失败");
            }
        }

        Workspace.ActiveDocument = project;
        Workspace.NotifyStructureChanged();
        project.SelectWorkspaceModelRow();
        project.StatusMessage = $"已打开“{project.DocumentDisplayName}”，载入 {loaded.Count - 1} 个成员文件。"
            + (skipped.Count == 0 ? "" : $"有 {skipped.Count} 个成员未载入。");
        if (skipped.Count > 0)
        {
            project.FileMessageTitle = "工程打开结果";
            project.FileMessageText = string.Join(Environment.NewLine, skipped);
            project.IsFileMessageOpen = true;
        }
    }
}
