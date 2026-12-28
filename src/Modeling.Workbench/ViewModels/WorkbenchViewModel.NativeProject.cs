using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Shared;
using Modeling.ModelXml.Export;
using Modeling.ModelXml.Parsing;
using Modeling.Persistence.Storage;
using Modeling.Workbench.Localization;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    private static readonly HashSet<string> NativeExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".prj", ".pdm", ".cdm", ".ldm", ".bpm", ".oom", ".rqm", ".xsm", ".eam", ".dmm", ".xml" };
    private ModelDocument? _nativeBaseline;
    private string? _nativeContent;
    private string? _nativePath;
    private bool _saveInNativeFormat;

    /// <summary>团队项目的成员由服务器管理，审阅者不可修改工程引用。</summary>
    internal bool CanAddProjectMember => CurrentDocument.Kind == ModelKind.Project && !IsTeamDocument && !_session.IsReadOnly;

    /// <summary>把现有文件登记到指定的项目目录，保留原文件并由项目页签统一保存和撤销。</summary>
    /// <param name="node">右键选中的工程根或虚拟目录。</param>
    [RelayCommand]
    private async Task AddProjectMemberAsync(BrowserTreeNodeViewModel? node)
    {
        if (node is not { CanAddProjectMember: true } || node.Owner != this) return;
        string title = UiText.Get("AddProjectMember");
        try
        {
            string[] patterns = NativeExtensions.Where(ext => ext is not (".prj" or ".xml")).Select(ext => "*" + ext).ToArray();
            if (await _platformService.OpenTextFileAsync(title, patterns) is not { } selected) return;
            string extension = Path.GetExtension(selected.FileName).ToLowerInvariant();
            if (!NativeExtensions.Contains(extension) || extension is ".prj" or ".xml")
                throw new InvalidDataException(UiText.Get("SelectNativeMember"));

            var member = await Task.Run(() => MultiModelXmlImporter.ReadProjectMember(selected.Content, selected.FileName));
            if (!Workspace.Documents.Contains(this) || !CanAddProjectMember) return;
            member.FolderPath = [.. node.ProjectFolderPath];
            member.Location = CreateProjectLocation(selected.FileName, selected.LocalPath);
            Workspace.ActiveDocument = this;
            if (CurrentDocument.ProjectDocuments.Any(item => SameProjectFile(item, member)))
            {
                SetStatus("ProjectMemberExists", selected.FileName);
                return;
            }

            _session.ExecuteEdit(title, document =>
            {
                document.ProjectDocuments.Add(member);
                var diagram = document.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.ProjectDependency);
                diagram?.NodeSymbols.Add(member.CreateSymbol(diagram.NodeSymbols.Count));
            });
            foreach (var row in WorkspaceExplorerRoots.SelectMany(root => root.DescendantsAndSelf()))
                if (row.Owner == this && row.StateKey == node.StateKey) row.IsExpanded = true;
            if (IsProjectFileReadOnly()) SetStatus("ProjectFileReadOnly", Path.GetFileName(_nativePath));
            else SetStatus("ProjectMemberAdded", selected.FileName, node.Title);
        }
        catch (Exception ex) { Workspace.ActiveDocument?.ShowFileError(title, ex.Message); }
    }

    /// <summary>签出后可以在原会话重试保存，不缓存打开时的只读状态。</summary>
    private bool IsProjectFileReadOnly() => CurrentDocument.Kind == ModelKind.Project && _nativePath != null
        && new FileInfo(_nativePath) is { Exists: true, IsReadOnly: true };

    /// <summary>虚拟项目目录不参与磁盘路径计算。不同盘符使用绝对文件 URI。</summary>
    private string CreateProjectLocation(string fileName, string? path)
    {
        string relative = fileName;
        if (path != null)
        {
            string? projectPath = _nativePath ?? _directoryProjectSource;
            if (projectPath == null) return new Uri(path).AbsoluteUri;
            relative = Path.GetRelativePath(Path.GetDirectoryName(projectPath)!, path);
            if (Path.IsPathRooted(relative)) return new Uri(path).AbsoluteUri;
        }
        return "file:///%[PRJ_ROOT_DIR]%/" + string.Join("/", relative.Split(Path.DirectorySeparatorChar).Select(Uri.EscapeDataString));
    }

    /// <summary>按实际文件位置去重，允许同名的概念模型和物理模型共存。</summary>
    private bool SameProjectFile(ProjectDocumentItem existing, ProjectDocumentItem candidate)
    {
        string left = ProjectMemberLocation(existing), right = ProjectMemberLocation(candidate);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (left.Equals(right, comparison)) return true;
        try
        {
            string project = _nativePath ?? _directoryProjectSource ?? Path.GetFullPath("model.prj");
            return ResolveMemberPath(project, left) is { } path && path.Equals(ResolveMemberPath(project, right), comparison);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return false; }
    }

    /// <summary>从项目树的右键入口打开成员，调用该树节点所属的项目会话。</summary>
    /// <param name="node">已展开的模型或待解析的项目条目。空节点不执行操作。</param>
    /// <returns>切换到已打开会话或完成成员加载的任务。</returns>
    [RelayCommand]
    private Task OpenProjectMemberAsync(BrowserTreeNodeViewModel? node)
    {
        if (node is { ProjectOwner: { } project, ProjectMemberId: { } id, Owner: { } member })
        {
            // 右键菜单可能仍持有改址前的树节点，此时按当前条目重新定位。
            if (!Workspace.Documents.Contains(member) || !project.CurrentDocument.ProjectDocuments.Any(
                    item => item.Id == id && item.Location == node.ProjectLocation))
                return project.OpenProjectMemberByIdAsync(id);
            Workspace.ActiveDocument = member;
            node.IsExpanded = true;
            return Task.CompletedTask;
        }

        return node is { IsProjectMember: true }
            ? (node.Owner ?? this).OpenProjectMemberByIdAsync(node.ObjectId)
            : Task.CompletedTask;
    }

    /// <summary>解析项目成员文件位置。浏览器或文件未找到时由用户选择对应的同名模型。</summary>
    private async Task OpenProjectMemberByIdAsync(string id)
    {
        if (CurrentDocument.ProjectDocuments.FirstOrDefault(i => i.Id == id) is not { } member) return;
        if (Workspace.FindProjectMember(this, member) is { } opened)
        {
            Workspace.ActiveDocument = opened;
            return;
        }

        try
        {
            string location = ProjectMemberLocation(member);
            if (_isSharedWorkingCopy)
            {
                await Workspace.Team.OpenProjectReferenceAsync(this, member, location);
                return;
            }
            string name = location.Split('/').Last();
            string extension = Path.GetExtension(name);
            if (!NativeExtensions.Contains(extension))
            {
                ShowFileError("打开项目成员", $"“{member.Name}”引用的是 {extension} 文件。请用相应程序打开该文件。");
                return;
            }
            string? path = _nativePath == null ? null : ResolveMemberPath(_nativePath, location);
            if (!OperatingSystem.IsBrowser() && path != null && File.Exists(path))
            {
                OpenModelFile((Path.GetFileName(path), path, await ReadModelFileAsync(path)), projectMember: member);
                return;
            }
            if (await _platformService.OpenTextFileAsync($"定位项目模型 {name}", [$"*{extension}"]) is not { } selected) return;
            if (!string.Equals(selected.FileName, name, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"项目成员需要文件“{name}”，选择的是“{selected.FileName}”。");
            OpenModelFile(selected, projectMember: member);
        }
        catch (Exception ex) { ShowFileError($"打开项目成员“{member.Name}”", ex.Message); }
    }

    /// <summary>去除源文件 file URI 外壳并解码路径，保留工程根目录变量供相对解析。</summary>
    private static string ProjectMemberLocation(ProjectDocumentItem member)
    {
        string value = member.Location.Trim().Replace('\\', '/');
        if (value.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
        {
            value = value[8..];
            // 的绝对文件 URI 在 Windows 上既可能用 C:，也可能用旧式 C|。
            if (value.Length >= 2 && char.IsAsciiLetter(value[0]) && value[1] == '|')
                value = value[0] + ":" + value[2..];
            if (!value.StartsWith("%[", StringComparison.Ordinal) && !(value.Length >= 2 && value[1] == ':'))
                value = "/" + value;
        }
        else if (value.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) value = "//" + value[7..];
        return Uri.UnescapeDataString(value);
    }

    /// <summary>支持源文件工程变量、相对路径及当前操作系统可访问的绝对路径。</summary>
    private static string? ResolveMemberPath(string projectPath, string location)
    {
        const string root = "%[PRJ_ROOT_DIR]%";
        string folder = Path.GetDirectoryName(projectPath)!;
        if (location.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            location = location[root.Length..].TrimStart('/');
        else if (!OperatingSystem.IsWindows() && location.Length >= 2 && location[1] == ':') return null;
        if (location.Contains("://", StringComparison.Ordinal) || location.Contains("%[", StringComparison.Ordinal)) return null;
        return Path.GetFullPath(location, folder);
    }

    /// <summary>在正常对象浏览器中展示工程定义的原始文件夹顺序和项目成员命中路径。</summary>
    /// <param name="group">接收成员与目录的项目树分组。</param>
    /// <param name="document">提供登记顺序与目录信息的项目文档。</param>
    /// <param name="keyword">工作区搜索词，空值表示全部。</param>
    /// <param name="openedNode">可选的已打开成员节点构造器，未打开时保留文件引用行。</param>
    private static void AddProjectMembers(BrowserTreeNodeViewModel group, ModelDocument document, string keyword,
        Func<ProjectDocumentItem, BrowserTreeNodeViewModel?>? openedNode = null)
    {
        foreach (var item in document.ProjectDocuments)
        {
            var folders = item.FolderPath;
            BrowserTreeNodeViewModel? opened = openedNode?.Invoke(item);
            if (opened is null && keyword.Length > 0 && !new[] { item.Name, item.Location }.Concat(folders)
                    .Any(text => text.Contains(keyword, StringComparison.OrdinalIgnoreCase))) continue;
            BrowserTreeNodeViewModel parent = group;
            string prefix = "";
            foreach (var folder in folders)
            {
                prefix += "/" + folder;
                var node = parent.Children.FirstOrDefault(n => n.Category == "ProjectFolder" && n.ObjectId == prefix);
                if (node == null)
                {
                    node = new("ProjectFolder", prefix, folder, badgeText: "DIR", isExpanded: true)
                    {
                        ProjectFolderPath = [.. parent.ProjectFolderPath, folder]
                    };
                    parent.Children.Add(node);
                }
                parent = node;
            }
            if (opened != null)
            {
                parent.Children.Add(opened);
                continue;
            }

            // 路径是双击打开的实际目标。旧工程可能把不认识的附件默认登记为物理模型。
            string extension = Path.GetExtension(ProjectMemberLocation(item)).TrimStart('.');
            var type = extension.Length == 0
                ? ModelCatalog.FirstOrDefault(entry => entry.Model == item.Kind)
                : ModelCatalog.FirstOrDefault(entry => entry.ShortCode.Equals(extension, StringComparison.OrdinalIgnoreCase));
            parent.Children.Add(new BrowserTreeNodeViewModel("ProjectDocument", item.Id, item.Name, item.Location,
                type?.ShortCode ?? "DOC", type?.AccentHex ?? "#475569") { ProjectLocation = item.Location });
        }
    }

    /// <summary>保存原生会话并更新底稿。成员文件由其自身页签保存，项目页签保存工程定义。</summary>
    private async Task<bool> TrySaveNativeModelAsync()
    {
        try
        {
            var snapshot = CurrentDocument;
            var markSaved = _session.CaptureSavePoint();
            var (extension, content) = BuildNativeExport(snapshot);
            if (_pdImporter.ImportFromXml(content, $"model.{extension}").Document is not { } verified || verified.Kind != snapshot.Kind)
                throw new IOException("保存内容未通过模型格式回读，已停止写入。");
            string name;
            if (_nativePath != null && !OperatingSystem.IsBrowser())
            {
                if (content != _nativeContent)
                {
                    if (IsProjectFileReadOnly())
                        throw new IOException(UiText.Format("ProjectFileReadOnly", Path.GetFileName(_nativePath)));
                    await AtomicNativeFileStorage.ReplaceAsync(_nativePath, _nativeContent!, content);
                }
                name = _nativePath;
            }
            else
            {
                var saved = await _platformService.SaveTextFileAsync("保存模型文件",
                    _sourceFile is { } source ? Path.GetFileName(source) : $"{SanitizeFileName(snapshot.DisplayName)}.{extension}", extension, content);
                if (saved is not { } file) return false;
                _nativePath = file.LocalPath;
                name = file.LocalPath ?? file.FileName;
            }
            _nativeContent = content;
            _nativeBaseline = snapshot;
            _sourceFile = name;
            markSaved(null);
            SetStatus(HasUnsavedChanges ? "SavedEarlierVersion" : "ModelSaved", name);
            return !HasUnsavedChanges;
        }
        catch (Exception ex) { ShowFileError("保存模型文件", ex.Message); return false; }
    }
}
