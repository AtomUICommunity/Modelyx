using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Documents;
using Modeling.Domain.ProjectModel;
using Modeling.Workbench.Services.AuditFields;

namespace Modeling.Workbench.ViewModels;

/// <summary>维护同一窗口打开的文档与目录树。每个工作台保留自己的图纸、检查结果、文件路径和撤销历史。</summary>
public sealed partial class ModelWorkspaceViewModel : ObservableObject
{
    /// <summary>桌面宿主指定的个人生成记录目录，浏览器和未配置的宿主不读写本机路径。</summary>
    public string? GenerationHistoryDirectory { get; set; }

    /// <summary>建立无宿主的临时工作区，字段库只随该工作区保留。</summary>
    public ModelWorkspaceViewModel() : this(new MemoryAuditFieldStore()) { }

    /// <summary>使用宿主指定的个人存储，让本工作区所有模型共享字段定义。</summary>
    internal ModelWorkspaceViewModel(IAuditFieldStore store)
    {
        AuditFieldLibrary = new(store);
        Team = new(this);
        Ai = new(this);
    }

    /// <summary>跨文档共享的团队会话与仓库目录。</summary>
    public TeamWorkspaceViewModel Team { get; }

    /// <summary>桌面 AI 服务控制面板，未绑定桌面宿主时不可用。</summary>
    public DesktopMcpViewModel Ai { get; }

    /// <summary>个人维护的审计字段，可供所有打开的 CDM 和 LDM 在生成时勾选。</summary>
    public AuditFieldLibrary AuditFieldLibrary { get; }

    private readonly Dictionary<WorkbenchViewModel, string?> _documentFolders = [];
    private readonly Dictionary<WorkbenchViewModel, List<WorkbenchViewModel>> _targetModelLinks = [];

    // 同一成员的文件位置可以修改、撤销和重做。分别保留各位置尚未关闭的页签，避免覆盖旧页签的未保存编辑。
    private readonly Dictionary<(WorkbenchViewModel Project, string MemberId, string Location), WorkbenchViewModel> _projectMemberSessions = [];

    /// <summary>仅列举当前工程快照仍引用的会话，供对象树与自动化目录解析共同使用。改址或删除后，旧页签独立保留。</summary>
    internal IEnumerable<KeyValuePair<(WorkbenchViewModel Project, string MemberId), WorkbenchViewModel>> ProjectMemberSessions
    {
        get
        {
            if (_projectMemberSessions.Count == 0) yield break;
            foreach (var project in Documents)
                foreach (var item in project.CurrentDocument.ProjectDocuments)
                    if (FindProjectMember(project, item) is { } member)
                        yield return new((project, item.Id), member);
        }
    }

    /// <summary>按发起读取时的工程条目登记页签，保留浏览器和团队工作区没有本地绝对路径的成员关联。</summary>
    /// <param name="project">引用该成员的工程页签。</param>
    /// <param name="item">读取前取得的成员快照，异步读取期间改址不会把旧文件挂到新位置。</param>
    /// <param name="member">成功打开或复用的成员页签。</param>
    internal void RegisterProjectMember(WorkbenchViewModel project, ProjectDocumentItem item, WorkbenchViewModel member)
    {
        if (Documents.Contains(project))
            _projectMemberSessions[(project, item.Id, item.Location)] = member;
    }

    /// <summary>查找当前成员在指定位置打开的页签，文件位置改变后必须重新解析引用。</summary>
    /// <param name="project">成员所属的工程页签。</param>
    /// <param name="item">要打开的工程条目。</param>
    /// <returns>匹配的已打开页签，未打开或已关闭时返回空。</returns>
    internal WorkbenchViewModel? FindProjectMember(WorkbenchViewModel project, ProjectDocumentItem item) =>
        _projectMemberSessions.GetValueOrDefault((project, item.Id, item.Location));

    /// <summary>是否有成员目录选择或批量加载正在进行，限制同一窗口同时只处理一次目录选择。</summary>
    [ObservableProperty] private bool _isOpeningProjectDirectory;

    /// <summary>已打开的文档，按首次打开顺序显示在窗口菜单和文档条。</summary>
    public ObservableCollection<WorkbenchViewModel> Documents { get; } = [];

    /// <summary>工作区内的自定义分组目录集合（支持多级嵌套，对应 的 Workspace Folder）。</summary>
    public ObservableCollection<WorkspaceFolderItem> Folders { get; } = [];

    /// <summary>整个窗口共用一棵对象树，切换页签时保留各模型当前的展开状态。</summary>
    internal ObservableCollection<BrowserTreeNodeViewModel> ExplorerRoots { get; } = [];

    /// <summary>当工作区目录、文档归属、名称或生成关系发生变化时触发。</summary>
    public event EventHandler? StructureChanged;

    /// <summary>当前接受编辑和保存操作的工作台。最后一份文档关闭后由空白工作台承载开始页。</summary>
    [ObservableProperty] private WorkbenchViewModel? _activeDocument;

    /// <summary>工作区内是否有可编辑的文档。</summary>
    public bool HasDocuments => Documents.Count != 0;

    /// <summary>检查是否还有编辑弹窗或文件写入占用工作台。逐一处理退出提示时需要反复核对。</summary>
    internal bool IsWindowCloseBlocked
    {
        get
        {
            var active = ActiveDocument;
            return Documents.Any(doc => doc.IsSaveInProgress) || (active != null &&
                (active.IsFileDialogOpen || active.IsCheckModelOpen || active.IsTablePropertiesOpen ||
                 active.IsConnectionEditOpen || active.IsObjectPropertiesOpen || active.IsDatabaseGenerationOpen ||
                 active.PrintPreview.IsOpen || active.IsModelGenerationOrRenameOpen));
        }
    }

    /// <summary>逐份确认未保存的文档。每次响应后重新检查所有页签，防止其他客户端在退出期间编辑了已处理的文档。</summary>
    /// <param name="close">没有待处理的修改时在界面线程立即关闭当前窗口。</param>
    internal void ConfirmWindowClose(Action close)
    {
        // 每次退出请求单独记录已确认的版本。取消会丢弃这组确认，再次退出仍需询问。
        Dictionary<WorkbenchViewModel, ModelDocument> confirmed = [];
        ConfirmNext();

        /// <summary>只跳过仍然处于已确认版本的页签，最后一次核对与关闭之间不让出界面线程。</summary>
        void ConfirmNext()
        {
            if (IsWindowCloseBlocked) return;
            var next = Documents.FirstOrDefault(doc => doc.HasUnsavedChanges &&
                !ReferenceEquals(confirmed.GetValueOrDefault(doc), doc.CurrentDocument));
            if (next == null) { close(); return; }
            var version = next.CurrentDocument;
            ActiveDocument = next;
            next.ConfirmClose(() =>
            {
                confirmed[next] = version;
                Avalonia.Threading.Dispatcher.UIThread.Post(ConfirmNext);
            });
        }
    }

    /// <summary>浏览器无法确认一批下载是否全部获准，仅在桌面端提供批量写入。</summary>
    public bool SupportsSaveAll => !OperatingSystem.IsBrowser();

    /// <summary>按页签顺序逐份保存调用时有修改的本地文档。失败或取消后停在对应页签，保留之前已完成的保存。</summary>
    /// <returns>所有待处理模型均写入，或第一项无法保存时完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(SupportsSaveAll))]
    private async Task SaveAllAsync()
    {
        if (!SupportsSaveAll || !HasDocuments || SaveAllCommand.IsRunning) return;
        var pending = Documents.Where(doc => doc.NeedsLocalSave).ToArray();
        int saved = 0;
        foreach (var document in pending)
        {
            // 文件选择期间页签可能已关闭，或已通过单独保存、撤销回到保存点。
            if (!Documents.Contains(document) || !document.NeedsLocalSave) continue;
            if (!await document.TrySaveModelAsync(false))
            {
                if (Documents.Contains(document))
                {
                    ActiveDocument = document;
                    if (!document.IsFileMessageOpen) document.SetStatus("SaveAllStopped", saved, document.DocumentDisplayName);
                }
                return;
            }
            saved++;
        }
        // 不切换成功保存的后台页签。重新统计可能在保存期间发生的修改，避免误报已经全部保存。
        int remaining = Documents.Count(doc => doc.HasUnsavedChanges);
        ActiveDocument?.SetStatus("SaveAllResult", saved, remaining);
    }

    /// <summary>活动文档切换时，仅更新前后两个文档标签的选中外观并通知工作区树同步。</summary>
    partial void OnActiveDocumentChanged(WorkbenchViewModel? oldValue, WorkbenchViewModel? newValue)
    {
        oldValue?.NotifyTabSelection();
        oldValue?.CancelBrowserSearch();
        newValue?.NotifyTabSelection();
        if (newValue is not null)
        {
            if (ExplorerRoots.Count == 0)
                newValue.RefreshWorkspaceExplorer();
            else newValue.ScheduleBrowserSearch();
            newValue.SelectWorkspaceModelRow();
        }
    }

    /// <summary>按标签顺序循环激活下一个打开的模型。</summary>
    public void NextDocument()
    {
        if (Documents.Count > 0 && ActiveDocument != null)
            ActiveDocument = Documents[(Documents.IndexOf(ActiveDocument) + 1) % Documents.Count];
    }

    /// <summary>基于工作区现有全部模型名称，生成永不重复的唯一默认模型名（例如 <c>物理数据模型 1</c>、<c>物理数据模型 2</c>）。</summary>
    /// <param name="basePrefix">基础名称前缀。</param>
    /// <returns>在当前工作区内唯一的模型名称。</returns>
    public string GenerateUniqueModelName(string basePrefix)
    {
        string prefix = string.IsNullOrWhiteSpace(basePrefix) ? "新模型" : basePrefix.Trim();
        HashSet<string> existing = Documents
            .Select(d => d.DocumentDisplayName?.Trim() ?? string.Empty)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        int seq = 1;
        while (existing.Contains($"{prefix} {seq}"))
        {
            seq++;
        }

        return $"{prefix} {seq}";
    }

    /// <summary>在工作区根目录下或指定上级目录下新建一个不重名的目录节点。</summary>
    /// <param name="baseName">建议目录名。</param>
    /// <param name="parentFolderId">可选上级目录标识。</param>
    /// <returns>新建的工作区目录项。</returns>
    public WorkspaceFolderItem CreateFolder(string? baseName = null, string? parentFolderId = null)
    {
        string prefix = string.IsNullOrWhiteSpace(baseName) ? "新建目录" : baseName.Trim();
        HashSet<string> siblingNames = Folders
            .Where(f => string.Equals(f.ParentFolderId, parentFolderId, StringComparison.Ordinal))
            .Select(f => f.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string candidate = prefix;
        int seq = 1;
        while (siblingNames.Contains(candidate))
        {
            candidate = $"{prefix}_{seq++}";
        }

        WorkspaceFolderItem folder = new(candidate, parentFolderId);
        Folders.Add(folder);
        NotifyStructureChanged();
        return folder;
    }

    /// <summary>重命名指定工作区目录。</summary>
    /// <param name="folderId">目录标识。</param>
    /// <param name="newName">新名称。</param>
    /// <returns>修改成功返回 <c>true</c>。</returns>
    public bool RenameFolder(string folderId, string newName)
    {
        string trimmed = newName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed)) return false;

        WorkspaceFolderItem? folder = Folders.FirstOrDefault(f => string.Equals(f.Id, folderId, StringComparison.Ordinal));
        if (folder is null) return false;

        folder.Name = trimmed;
        NotifyStructureChanged();
        return true;
    }

    /// <summary>删除指定工作区目录，并将其下属子目录与模型安全提升至其上级目录，避免误删数据。</summary>
    /// <param name="folderId">待删除目录标识。</param>
    /// <returns>删除成功返回 <c>true</c>。</returns>
    public bool DeleteFolder(string folderId)
    {
        WorkspaceFolderItem? folder = Folders.FirstOrDefault(f => string.Equals(f.Id, folderId, StringComparison.Ordinal));
        if (folder is null) return false;

        string? parentId = folder.ParentFolderId;
        foreach (WorkspaceFolderItem child in Folders.Where(f => string.Equals(f.ParentFolderId, folderId, StringComparison.Ordinal)))
        {
            child.ParentFolderId = parentId;
        }

        foreach (var document in _documentFolders.Keys.ToList())
        {
            if (string.Equals(_documentFolders[document], folderId, StringComparison.Ordinal))
            {
                _documentFolders[document] = parentId;
            }
        }

        Folders.Remove(folder);
        NotifyStructureChanged();
        return true;
    }

    /// <summary>设置指定模型文档所属的工作区目录。</summary>
    /// <param name="documentId">文档稳定标识。</param>
    /// <param name="folderId">目标目录标识；为空表示移回工作区根目录。</param>
    public void AssignDocumentFolder(string documentId, string? folderId)
    {
        if (FindOpenDocument(documentId) is { } document) AssignDocumentFolder(document, folderId);
    }

    /// <summary>按打开会话归档，同一模型文件的独立副本可以放在不同目录中。</summary>
    /// <param name="document">当前工作区中已打开的文档。</param>
    /// <param name="folderId">目标目录标识，空值表示工作区根目录。</param>
    public void AssignDocumentFolder(WorkbenchViewModel document, string? folderId)
    {
        if (!Documents.Contains(document)) return;
        _documentFolders[document] = string.IsNullOrWhiteSpace(folderId) ? null : folderId;
        NotifyStructureChanged();
    }

    /// <summary>获取指定模型文档当前所属的工作区目录标识。</summary>
    /// <param name="documentId">文档稳定标识。</param>
    /// <returns>目录标识或 <c>null</c>。</returns>
    public string? GetDocumentFolderId(string documentId) =>
        FindOpenDocument(documentId) is { } document ? GetDocumentFolderId(document) : null;

    /// <summary>查询指定打开会话对应的目录；根目录下的会话返回空值。</summary>
    internal string? GetDocumentFolderId(WorkbenchViewModel document) => _documentFolders.GetValueOrDefault(document);

    /// <summary>兼容使用领域标识的调用；存在同标识副本时优先匹配当前打开的那一份。</summary>
    private WorkbenchViewModel? FindOpenDocument(string documentId) =>
        ActiveDocument is { } active && active.CurrentDocument.Id == documentId && Documents.Contains(active)
            ? active : Documents.FirstOrDefault(d => d.CurrentDocument.Id == documentId);

    /// <summary>获取指定目录从工作区根开始的完整斜杠路径（例如 <c>MSDB/NEW</c>），供 <c>.sws</c> 持久化使用。</summary>
    /// <param name="folderId">目录标识。</param>
    /// <returns>斜杠分隔路径；找不到或位于根目录时返回空字符串。</returns>
    public string GetFolderPath(string? folderId)
    {
        if (string.IsNullOrWhiteSpace(folderId))
        {
            return string.Empty;
        }

        List<string> segments = [];
        HashSet<string> visited = new(StringComparer.Ordinal);
        string? currentId = folderId;
        while (!string.IsNullOrWhiteSpace(currentId) && visited.Add(currentId))
        {
            WorkspaceFolderItem? folder = Folders.FirstOrDefault(f => string.Equals(f.Id, currentId, StringComparison.Ordinal));
            if (folder is null)
            {
                break;
            }

            segments.Add(folder.Name);
            currentId = folder.ParentFolderId;
        }

        segments.Reverse();
        return string.Join("/", segments);
    }

    /// <summary>按斜杠路径逐级查找或补建工作区目录树（用于打开含 <c>&lt;Folder&gt;</c> 的 <c>.sws</c> 工作空间）。</summary>
    /// <param name="folderPath">斜杠分隔的多级目录路径。</param>
    /// <returns>末级目录标识；路径为空时返回 <c>null</c>。</returns>
    public string? EnsureFolderPath(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return null;
        }

        string[] segments = folderPath
            .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        string? parentId = null;
        bool createdAny = false;
        foreach (string segment in segments)
        {
            WorkspaceFolderItem? existing = Folders.FirstOrDefault(f =>
                string.Equals(f.ParentFolderId, parentId, StringComparison.Ordinal) &&
                string.Equals(f.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                existing = new WorkspaceFolderItem(segment, parentId);
                Folders.Add(existing);
                createdAny = true;
            }

            parentId = existing.Id;
        }

        if (createdAny)
        {
            NotifyStructureChanged();
        }

        return parentId;
    }

    /// <summary>记录某源模型生成目标模型（如 CDM → PDM）的溯源关系，用于在对象浏览器「Target Models」中展示。</summary>
    /// <param name="sourceDocId">源模型文档标识。</param>
    /// <param name="targetDocId">目标模型文档标识。</param>
    public void RegisterTargetModelLink(string sourceDocId, string targetDocId)
    {
        if (FindOpenDocument(sourceDocId) is { } source && FindOpenDocument(targetDocId) is { } target)
            RegisterTargetModelLink(source, target);
    }

    /// <summary>记录一次源会话到目标会话的生成关系，两个同标识副本的生成历史互相独立。</summary>
    internal void RegisterTargetModelLink(WorkbenchViewModel source, WorkbenchViewModel target)
    {
        if (!_targetModelLinks.TryGetValue(source, out var list))
        {
            list = [];
            _targetModelLinks[source] = list;
        }

        if (!list.Contains(target))
        {
            list.Add(target);
            NotifyStructureChanged();
        }
    }

    /// <summary>获取指定源模型关联的全部目标模型文档。</summary>
    /// <param name="sourceDocId">源模型文档标识。</param>
    /// <returns>仍在工作区中打开的目标模型工作台集合。</returns>
    public IReadOnlyList<WorkbenchViewModel> GetTargetModels(string sourceDocId)
    {
        return FindOpenDocument(sourceDocId) is { } document ? GetTargetModels(document) : [];
    }

    /// <summary>获取从该工作台会话生成且尚未关闭的目标模型。</summary>
    internal IReadOnlyList<WorkbenchViewModel> GetTargetModels(WorkbenchViewModel source)
    {
        // 两个同 ID 的副本同时打开时不能猜测归属，仅采用本会话明确创建的关联。
        var targets = _targetModelLinks.TryGetValue(source, out var links) ? links.ToList() : [];
        if (Documents.Count(vm => vm.SharedOrigin == source.SharedOrigin && vm.CurrentDocument.Id == source.CurrentDocument.Id) == 1)
        {
            foreach (var vm in Documents.Where(vm => vm != source && vm.SharedOrigin == source.SharedOrigin &&
                vm.CurrentDocument.GeneratedFromDocumentId == source.CurrentDocument.Id &&
                vm.CurrentDocument.GeneratedFromKind is not null && !targets.Contains(vm)))
                targets.Add(vm);
        }
        return targets;
    }

    /// <summary>通知所有已打开文档刷新工作区层级目录树。</summary>
    public void NotifyStructureChanged()
    {
        ActiveDocument?.RefreshWorkspaceExplorer();
        StructureChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>加入一份独立文档并显示。已打开的文档仅切回前台。</summary>
    /// <param name="document">目标文档工作台。</param>
    /// <param name="folderId">可选所属工作区目录标识。</param>
    internal void Open(WorkbenchViewModel document, string? folderId = null)
    {
        if (Documents.Contains(document))
        {
            // 页签切换只更新活动会话，保留原来的树节点、滚动位置和双击目标。
            ActiveDocument = document;
            return;
        }

        Documents.Add(document);
        if (!string.IsNullOrWhiteSpace(folderId)) _documentFolders[document] = folderId;
        OnPropertyChanged(nameof(HasDocuments));
        ActiveDocument = document;
        NotifyStructureChanged();
        document.SelectWorkspaceModelRow();
    }

    /// <summary>确认关闭后移除目标工作台，优先激活其左侧相邻文档。</summary>
    /// <param name="document">已经由用户确认可关闭的文档。</param>
    internal void Close(WorkbenchViewModel document)
    {
        int index = Documents.IndexOf(document);
        if (index < 0) return;
        _documentFolders.Remove(document);
        _targetModelLinks.Remove(document);
        // 同时移除已改址或撤销的关联，防止重做时再次激活已经关闭的页签。
        foreach (var entry in _projectMemberSessions.Where(entry => entry.Key.Project == document || entry.Value == document).ToArray())
            _projectMemberSessions.Remove(entry.Key);
        foreach (var targets in _targetModelLinks.Values) targets.Remove(document);
        Documents.RemoveAt(index);
        ActiveDocument = Documents.Count == 0 ? document.CreateStartPage() : Documents[Math.Max(0, index - 1)];
        OnPropertyChanged(nameof(HasDocuments));
        NotifyStructureChanged();
    }
}
