using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Application.Samples;
using Modeling.Application.Workspace;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Extensions;
using Modeling.Domain.Physical;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Shared;
using Modeling.Domain.Workspace;
using Modeling.Persistence.Workspace;
using Modeling.ModelXml.Export;
using Modeling.ModelXml.Parsing;
using Modeling.Workbench.Services;
using Modeling.Workbench.Services.AuditFields;

namespace Modeling.Workbench.ViewModels;

/// <summary>实现文件菜单、文档切换、模型类型选择及文件操作失败后的恢复。</summary>
public sealed partial class WorkbenchViewModel
{
    /// <summary>共享此窗口的所有文档。</summary>
    public ModelWorkspaceViewModel Workspace { get; }

    /// <summary>能够从空白图纸开始编辑的模型类型。</summary>
    public IReadOnlyList<NewModelType> ModelTypes => ModelCatalog;

    /// <summary>新建向导、页签和项目树共用类型短码和颜色，避免成员打开前后徽标改变。</summary>
    private static readonly IReadOnlyList<NewModelType> ModelCatalog =
    [
        new("物理数据模型 (PDM)", ModelKind.Physical, DiagramKind.PhysicalEr, "物理图", "PDM", "面向目标 DBMS 表、外键、索引与 DDL", "#254E7A"),
        new("概念数据模型 (CDM)", ModelKind.Conceptual, DiagramKind.ConceptualEr, "概念图", "CDM", "业务实体、共享数据项与关系抽象", "#0E7490"),
        new("逻辑数据模型 (LDM)", ModelKind.Logical, DiagramKind.LogicalEr, "逻辑图", "LDM", "独立于数据库的规范化逻辑实体", "#047857"),
        new("业务流程模型 (BPM)", ModelKind.BusinessProcess, DiagramKind.BusinessProcess, "业务流程图", "BPM", "组织泳道、流程活动、网关与 BPMN", "#B45309"),
        new("面向对象模型 (OOM)", ModelKind.ObjectOriented, DiagramKind.UmlClass, "类图", "OOM", "UML 类图、用例、时序与代码生成", "#4F46E5"),
        new("项目 (PRJ)", ModelKind.Project, DiagramKind.ProjectDependency, "项目图", "PRJ", "多模型协同与跨模型依赖矩阵", "#475569"),
        new("需求模型 (RQM)", ModelKind.Requirements, DiagramKind.RequirementsDocument, "需求文档", "RQM", "层级需求文档与设计对象追溯矩阵", "#BE185D"),
        new("XML 模式模型 (XSM)", ModelKind.XmlSchema, DiagramKind.XmlSchema, "XML 模式图", "XSM", "W3C XSD 元素、复杂类型与报文结构", "#7C3AED"),
        new("企业架构模型 (EAM)", ModelKind.EnterpriseArchitecture, DiagramKind.EnterpriseArchitecture, "架构图", "EAM", "业务/应用/技术/基础架构分层蓝图", "#1D4ED8"),
        new("数据移动模型 (DMM)", ModelKind.DataMovement, DiagramKind.DataMovement, "数据移动图", "DMM", "数据仓库 ETL 源、转换与目标流向", "#0F766E")
    ];

    /// <summary>新建模型对话框中可选的预置模板与 .xem 扩展包列表。</summary>
    public IReadOnlyList<NewModelTemplateOption> ModelTemplates { get; } =
    [
        new("Blank", "空白模型 (Blank)", "仅创建一张空白图纸，不预置默认域或扩展。"),
        new("EnterpriseAudit", "企业审计标准模板（含通用域）", "预置企业主键、时间戳与审计人标准数据域，便于统一建表规范。"),
        new("GovernanceXem", "数据治理扩展模板（预加载 .xem）", "预加载数据敏感度分级、PII 合规与主数据归属元模型扩展（.xem）。")
    ];

    /// <summary>新建模型向导当前选中的预置模板或扩展定义。</summary>
    [ObservableProperty] private NewModelTemplateOption? _selectedNewModelTemplate;

    /// <summary>当前模型类型选择，打开向导时默认为物理数据模型。</summary>
    [ObservableProperty] private NewModelType? _newModelType;
    /// <summary>模型名称草稿，仅在确定时写入新文档。</summary>
    [ObservableProperty] private string _newModelName = string.Empty;
    private string? _suggestedModelName;
    /// <summary>本次新建物理模型的目标数据库。</summary>
    [ObservableProperty] private DatabaseDialectKind _newModelDialect;
    /// <summary>是否需要显示物理模型数据库设置。</summary>
    public bool IsCreatingPhysicalModel => NewModelType?.Model == ModelKind.Physical;
    /// <summary>新建模型对话框是否可见。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsFileDialogOpen))] private bool _isNewModelOpen;
    /// <summary>必须由用户处理的文件操作消息。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsFileDialogOpen))] private bool _isFileMessageOpen;
    /// <summary>弹出的消息标题包含具体的失败操作。</summary>
    [ObservableProperty] private string _fileMessageTitle = string.Empty;
    /// <summary>可复制的错误详情、源文件位置或未保存提示。</summary>
    [ObservableProperty] private string _fileMessageText = string.Empty;
    /// <summary>新建表单中的验证错误。</summary>
    [ObservableProperty] private string _newModelError = string.Empty;
    /// <summary>为真时消息提供保存、放弃和取消三个分支。</summary>
    [ObservableProperty] private bool _isCloseConfirmation;
    /// <summary>任一文件对话框处于活动状态时禁止工作台快捷键。</summary>
    public bool IsFileDialogOpen => IsNewModelOpen || IsFileMessageOpen || IsProjectDirectorySelectionOpen;
    /// <summary>文档条显示未保存标记，无文件名的模型显示当前模型名称。</summary>
    public string DocumentTabTitle => _session.IsDirty ? DocumentDisplayName + " *" : DocumentDisplayName;

    /// <summary>获取带模型种类徽标的清晰标签标题（如 <c>[CDM] BASIC</c> / <c>[PDM] BASIC *</c>），彻底区分同名不同层模型。</summary>
    public string DocumentTabBadgeTitle => $"[{DocumentBadge}] {DocumentTabTitle}";

    /// <summary>混合工程按实际图种判断。多张物理图或不同 UML 图种仍然属于同一模型类别。</summary>
    public string DocumentBadge => CurrentDocument.Kind != ModelKind.Project &&
        CurrentDocument.Diagrams.Select(d => DiagramBadge(d.Kind)).Distinct().Skip(1).Any()
        ? "工程" : ShortModelKindCode(CurrentDocument.Kind);

    /// <summary>图纸标识独立于外层文档类型和当前激活图纸。</summary>
    private static string DiagramBadge(DiagramKind kind) => kind switch
    {
        DiagramKind.PhysicalEr => "PDM",
        DiagramKind.LogicalEr => "LDM",
        DiagramKind.ConceptualEr => "CDM",
        DiagramKind.BusinessProcess => "BPM",
        DiagramKind.ProjectDependency => "PRJ",
        DiagramKind.XmlSchema => "XSM",
        DiagramKind.EnterpriseArchitecture => "EAM",
        DiagramKind.DataMovement => "DMM",
        DiagramKind.RequirementsDocument or DiagramKind.RequirementsTraceability => "RQM",
        DiagramKind.FreeModel => "自由",
        _ => "OOM"
    };

    /// <summary>将模型主类型映射为 3 字母短代码。</summary>
    internal static string ShortModelKindCode(ModelKind kind) =>
        ModelCatalog.FirstOrDefault(type => type.Model == kind)?.ShortCode ?? "DOC";
    /// <summary>桌面窗口逐份确认退出时使用的脏状态。</summary>
    public bool HasUnsavedChanges => _session.IsDirty;

    /// <summary>本地批量保存仅处理有修改的本地文档，团队工作副本仍由用户选择提交或另存。</summary>
    internal bool NeedsLocalSave => HasUnsavedChanges && !_isSharedWorkingCopy && !IsHistoricalPreview;
    /// <summary>文档标签是否对应当前编辑器。</summary>
    public bool IsActiveDocument => Workspace.ActiveDocument == this;
    /// <summary>工作区切换后刷新当前标签的选中外观与标题徽章。</summary>
    internal void NotifyTabSelection()
    {
        OnPropertyChanged(nameof(IsActiveDocument));
        OnPropertyChanged(nameof(DocumentTabTitle));
        OnPropertyChanged(nameof(DocumentTabBadgeTitle));
    }
    /// <summary>根据工作区打开顺序切换至下一个模型。</summary>
    [RelayCommand] private void NextDocument() => Workspace.NextDocument();

    /// <summary>由用户明确选择后才修改数据库类型。切换活动文档只显示它的已有 DBMS。</summary>
    [RelayCommand] private void ChangeDbms(string name)
    {
        if (Enum.TryParse<DatabaseDialectKind>(name, out var dialect) && AvailableDialects.Contains(dialect))
            SelectedDialect = dialect;
    }

    /// <summary>从编辑菜单打开选中物理表的属性页。</summary>
    [RelayCommand] private void ShowSelectedTableProperties()
    {
        if (SelectedSymbolId is { } symbolId) HandleCanvasDoubleClick(symbolId);
        else if (SelectedForeignKeyId is { } relationId) OpenModelProperties("ModelRelation", relationId);
        else if (SelectedBrowserTreeNode is { HasObjectProperties: true } node) OpenBrowserProperties(node);
        else if (HasSelectedTable && SelectedTableId is { } tableId) OpenTableProperties(tableId);
    }

    /// <summary>编辑菜单针对当前图元或浏览器节点显示属性入口。</summary>
    public bool CanShowObjectProperties => SelectedSymbolId is not null || SelectedForeignKeyId is not null || SelectedBrowserTreeNode?.HasObjectProperties == true || HasSelectedTable;
    private Action? _afterCloseConfirmation;
    private string? _sourceFile;

    /// <summary>为工作区的开始页创建一个无内容的文件操作宿主。</summary>
    internal WorkbenchViewModel CreateStartPage() =>
        new(_platformService, _liveDatabaseCatalogReader, Workspace, SampleModelFactory.CreateBlankDocument());

    /// <summary>应用启动时提供空工作区，允许用户新建、打开或明确选择示例模型。</summary>
    public static ModelWorkspaceViewModel CreateWorkspace(IWorkbenchPlatformService platform, ILiveDatabaseCatalogReader? catalog)
        => CreateWorkspace(platform, catalog, new MemoryAuditFieldStore());

    /// <summary>创建带个人字段库存储的工作区。宿主传入桌面文件或浏览器站点存储。</summary>
    public static ModelWorkspaceViewModel CreateWorkspace(IWorkbenchPlatformService platform, ILiveDatabaseCatalogReader? catalog, IAuditFieldStore auditStore)
    {
        var workspace = new ModelWorkspaceViewModel(auditStore);
        workspace.ActiveDocument = new WorkbenchViewModel(platform, catalog, workspace, SampleModelFactory.CreateBlankDocument());
        return workspace;
    }

    /// <summary>将所选模型置于前台，恢复它的编辑位置和撤销栈。</summary>
    [RelayCommand] private void ActivateDocument() => Workspace.Open(this);

    /// <summary>打开新建对话框，初始化名称、模型和数据库选项。</summary>
    [RelayCommand]
    private void ShowNewModel()
    {
        IsCreatingSharedModel = false;
        NewModelType = ModelTypes[0];
        NewModelName = _suggestedModelName = DefaultNewModelName(ModelTypes[0]);
        NewModelDialect = SelectedDialect;
        SelectedNewModelTemplate = ModelTemplates[0];
        NewModelError = string.Empty;
        NewModelSearchQuery = string.Empty;
        SelectedNewModelCategory = "全部模型";
        IsNewModelOpen = true;
    }

    /// <summary>根据当前打开模型数生成便于区分的初始名称。</summary>
    private string DefaultNewModelName(NewModelType type) => Workspace.GenerateUniqueModelName(type.Name.Split(' ')[0]);

    /// <summary>切换模型类型时仅更新系统建议的名称，保留用户输入。</summary>
    partial void OnNewModelTypeChanged(NewModelType? oldValue, NewModelType? newValue)
    {
        // 筛选时列表可能先清空选择。仅在名称仍为上次建议值时更新。
        if (newValue != null && NewModelName == _suggestedModelName)
            NewModelName = _suggestedModelName = DefaultNewModelName(newValue);
        OnPropertyChanged(nameof(IsCreatingPhysicalModel));
    }

    /// <summary>校验新模型输入，选择对应工具箱，在独立文档中建立第一张图纸。</summary>
    [RelayCommand]
    private void CreateNewModel()
    {
        if (NewModelType is not { } type || string.IsNullOrWhiteSpace(NewModelName))
        {
            NewModelError = "请选择模型类型并填写模型名称。";
            return;
        }
        ModelDocument model = SampleModelFactory.CreateBlankDocument(NewModelDialect);
        model.DisplayName = NewModelName.Trim();
        model.Kind = type.Model;
        model.Diagrams[0].Kind = type.Diagram;
        model.Diagrams[0].Name = type.DiagramTitle + " 1";
        model.Diagrams[0].Description = string.Empty;
        ApplyNewModelTemplate(model, SelectedNewModelTemplate?.Key);
        IsNewModelOpen = false;
        string? folderId = _pendingNewModelFolderId;
        _pendingNewModelFolderId = null;
        bool shared = IsCreatingSharedModel;
        IsCreatingSharedModel = false;
        var opened = OpenDocument(model, null, null, [], folderId,
            prepare: shared ? vm =>
            {
                vm._isSharedWorkingCopy = true;
                vm.SharedOrigin = _draftOrigin;
            } : null, isNew: true);
        if (shared) opened.StatusMessage = "已新建共享草稿。编辑完成后，使用「团队 → 提交当前模型」。";
    }

    /// <summary>根据新建向导所选模板，为新建模型预加载企业标准数据域或 .xem 元模型扩展。</summary>
    /// <param name="model">新建的目标模型文档。</param>
    /// <param name="templateKey">选中的模板键名。</param>
    private static void ApplyNewModelTemplate(ModelDocument model, string? templateKey)
    {
        if (string.Equals(templateKey, "EnterpriseAudit", StringComparison.OrdinalIgnoreCase))
        {
            model.Domains.Add(new DataDomain { DisplayName = "企业主键标识", Code = "D_ID", LogicalType = LogicalDataType.BigInteger, Comment = "全局雪花或自增主键" });
            model.Domains.Add(new DataDomain { DisplayName = "审计时间戳", Code = "D_AUDIT_TIME", LogicalType = LogicalDataType.DateTime, Comment = "创建/更新审计时间" });
            model.Domains.Add(new DataDomain { DisplayName = "审计操作人", Code = "D_AUDIT_USER", LogicalType = LogicalDataType.VarChar, Length = 64, Comment = "创建/更新操作人账号" });
        }
        else if (string.Equals(templateKey, "GovernanceXem", StringComparison.OrdinalIgnoreCase))
        {
            model.MetamodelExtensions.Add(new MetamodelExtension
            {
                Name = "企业数据治理扩展 (.xem)",
                TargetMetaclass = "Table",
                Stereotype = "«MasterData»",
                AttributeName = "DataSteward",
                DefaultValue = "DataGovernanceTeam",
                Description = "标注表的主数据归属与治理责任团队"
            });
            model.MetamodelExtensions.Add(new MetamodelExtension
            {
                Name = "企业数据治理扩展 (.xem)",
                TargetMetaclass = "Column",
                Stereotype = "«PII»",
                AttributeName = "SensitivityLevel",
                DefaultValue = "Confidential",
                Description = "标注列的数据安全敏感级别（Public/Internal/Confidential/Restricted）"
            });
        }
    }

    /// <summary>只在 <c>.sws</c> 中登记已有文件的模型，避免为未保存的页签猜测文件名并在恢复时打开同名文件。</summary>
    /// <returns>写出工作空间清单或用户取消后完成的任务，不改变模型保存状态。</returns>
    [RelayCommand]
    private async Task SaveWorkspaceSwsAsync()
    {
        if (!Workspace.HasDocuments) return;
        // SWS 只保存本机文件引用。远程工作副本必须通过其团队工作区重新打开。
        var localDocuments = Workspace.Documents.Where(document => !document._isSharedWorkingCopy && !document.IsHistoricalPreview &&
            document._sourceFile is { Length: > 0 } path && IsSharedFile(path)).ToList();
        if (localDocuments.Count == 0)
        {
            SetStatus("WorkspaceNeedsFiles");
            return;
        }
        int skipped = Workspace.Documents.Count - localDocuments.Count;
        WorkspaceFileModel sws = new()
        {
            Name = "Modelyx Workspace",
            ActiveModelIndex = Math.Max(0, localDocuments.IndexOf(Workspace.ActiveDocument ?? this))
        };
        foreach (WorkspaceFolderItem folder in Workspace.Folders)
        {
            string folderPath = Workspace.GetFolderPath(folder.Id);
            if (!string.IsNullOrWhiteSpace(folderPath) && !sws.Folders.Contains(folderPath, StringComparer.OrdinalIgnoreCase))
            {
                sws.Folders.Add(folderPath);
            }
        }

        foreach (WorkbenchViewModel docVm in localDocuments)
        {
            sws.Models.Add(new WorkspaceModelEntry
            {
                Name = docVm.DocumentDisplayName,
                FilePath = docVm._sourceFile!,
                Kind = docVm.CurrentDocument.Kind,
                ModelId = docVm.CurrentDocument.Id,
                FolderPath = Workspace.GetFolderPath(Workspace.GetDocumentFolderId(docVm))
            });
        }

        SwsWorkspaceSerializer serializer = new();
        string xml = serializer.Serialize(sws);
        var saved = await ExportTextFileAsync("保存工作空间 (.sws)", "Modelyx.sws", "sws", xml);
        if (saved is { } file)
        {
            SetStatus("WorkspaceFilesSaved", file.LocalPath ?? file.FileName, sws.Models.Count, skipped);
        }
    }

    /// <summary>打开 <c>.sws</c> 工作空间文件并批量恢复其中登记的模型文档。</summary>
    [RelayCommand]
    private async Task OpenWorkspaceSwsAsync()
    {
        var picked = await ReadTextFileAsync("打开工作空间 (.sws)", ["*.sws"]);
        if (picked is not { } file) return;
        await RestoreWorkspaceSwsAsync(file.Content, file.LocalPath is null ? null : Path.GetDirectoryName(file.LocalPath));
    }

    /// <summary>解析 <c>.sws</c> 内容并逐一恢复可访问的模型文件，最后切回保存时的活动模型。</summary>
    /// <param name="swsContent"><c>.sws</c> XML 文本。</param>
    /// <param name="workspaceDirectory">工作空间所在目录（用于解析相对路径）。</param>
    internal async Task RestoreWorkspaceSwsAsync(string swsContent, string? workspaceDirectory)
    {
        try
        {
            SwsWorkspaceSerializer serializer = new();
            WorkspaceFileModel sws = serializer.Deserialize(swsContent, workspaceDirectory);
            foreach (string folderPath in sws.Folders)
            {
                Workspace.EnsureFolderPath(folderPath);
            }

            List<string> skipped = [];
            WorkbenchViewModel? preferred = null;
            for (int i = 0; i < sws.Models.Count; i++)
            {
                WorkspaceModelEntry entry = sws.Models[i];
                try
                {
                    // 单项失败后活动页签仍是上一份模型，必须按实际打开结果归档，不能移动无关页签。
                    string path = Path.GetFullPath(entry.FilePath);
                    var opened = OpenModelFile((Path.GetFileName(path), path, await ReadModelFileAsync(path)), showErrors: false);
                    if (opened is null)
                    {
                        skipped.Add(entry.FilePath);
                        continue;
                    }
                    if (!string.IsNullOrWhiteSpace(entry.FolderPath))
                        Workspace.AssignDocumentFolder(opened, Workspace.EnsureFolderPath(entry.FolderPath));
                    if (i == sws.ActiveModelIndex) preferred = opened;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                    or NotSupportedException or InvalidOperationException or System.Xml.XmlException or System.Text.Json.JsonException)
                {
                    skipped.Add(entry.FilePath);
                }
            }

            if (preferred is not null) Workspace.Open(preferred);
            Workspace.NotifyStructureChanged();
            var active = Workspace.ActiveDocument ?? this;
            active.SetStatus("WorkspaceFilesOpened", sws.Name, sws.Models.Count - skipped.Count, sws.Models.Count);
            if (skipped.Count > 0)
                active.ShowFileError("打开工作空间 (.sws)", active.StatusMessage + Environment.NewLine +
                    Localization.UiText.Get("WorkspaceSkippedFiles") + Environment.NewLine + string.Join(Environment.NewLine, skipped));
        }
        catch (Exception ex)
        {
            ShowFileError("打开工作空间 (.sws)", ex.Message);
        }
    }

    /// <summary>解析跨模型外部快捷方式（External Shortcut）并自动跳转到工作空间中的目标文档与对象。</summary>
    /// <param name="targetIdOrCode">快捷方式目标标识、源文件 ObjectID 或对象代码。</param>
    /// <returns>若成功解析并跳转返回 <c>true</c>。</returns>
    public bool JumpToExternalShortcut(string? targetIdOrCode)
    {
        var candidates = Workspace.Documents.Where(d => d._isSharedWorkingCopy == _isSharedWorkingCopy
            && (!_isSharedWorkingCopy || SharedOrigin == d.SharedOrigin)).ToArray();
        ExternalShortcutResolver resolver = new();
        ExternalShortcutTarget? resolved = resolver.Resolve(
            targetIdOrCode,
            candidates.Select(d => (d.CurrentDocument, d.SharedRelativePath ?? d._sourceFile ?? d._session.FilePath)),
            CurrentDocument.Id);
        if (resolved is null)
        {
            StatusMessage = $"未能在当前已打开的工作空间模型中解析外部快捷方式目标“{targetIdOrCode}”。";
            return false;
        }

        WorkbenchViewModel? targetVm = candidates.FirstOrDefault(d =>
            string.Equals(d.CurrentDocument.Id, resolved.TargetDocumentId, StringComparison.Ordinal));
        if (targetVm is null) return false;

        Workspace.Open(targetVm);
        if (string.Equals(resolved.TargetObjectKind, "Table", StringComparison.Ordinal))
        {
            targetVm.SelectedTableId = resolved.TargetObjectId;
        }
        else
        {
            Diagram? activeDiagram = targetVm.CurrentDocument.Diagrams.FirstOrDefault(d => d.Id == targetVm.ActiveDiagramId)
                ?? targetVm.CurrentDocument.Diagrams.FirstOrDefault();
            DiagramNodeSymbol? sym = activeDiagram?.NodeSymbols.FirstOrDefault(s =>
                string.Equals(s.ModelObjectId, resolved.TargetObjectId, StringComparison.Ordinal));
            if (sym is not null) targetVm.SelectedSymbolId = sym.Id;
        }

        targetVm.StatusMessage = $"已通过外部快捷方式跳转至模型“{resolved.TargetDocumentName}”中的 {resolved.TargetObjectKind}“{resolved.TargetObjectName}”。";
        return true;
    }

    /// <summary>将解析成功的文件放入新工作台，使原文档和未保存修改仍可访问。</summary>
    /// <param name="model">已经通过解析的领域模型。</param>
    /// <param name="source">来源名称或路径，新建模型为空。</param>
    /// <param name="jsonSavePath">可作为 JSON 保存目标的原路径。</param>
    /// <param name="diagnostics">打开模型时产生的诊断。</param>
    /// <param name="folderId">可选的工作区目录标识。</param>
    /// <param name="prepare">加入工作区前设置原生保存与项目归属信息的回调。</param>
    /// <param name="isNew">仅新建或生成的文档需要首次保存，打开的副本、示例和预览保持原状。</param>
    /// <returns>已经加入工作区的编辑会话。</returns>
    private WorkbenchViewModel OpenDocument(ModelDocument model, string? source, string? jsonSavePath, IEnumerable<ModelDiagnostic> diagnostics,
        string? folderId = null, Action<WorkbenchViewModel>? prepare = null, bool isNew = false)
    {
        var opened = new WorkbenchViewModel(_platformService, _liveDatabaseCatalogReader, Workspace, model, isNew);
        opened._sourceFile = source;
        opened._externalDiagnostics.AddRange(diagnostics);
        if (jsonSavePath != null) opened._session.MarkSaved(jsonSavePath);
        else opened.RefreshDiagnostics();
        opened.SetStatus(source is null ? "CreatedModel" : "OpenedModel", source ?? model.DisplayName);
        prepare?.Invoke(opened);
        Workspace.Open(opened, folderId);
        return opened;
    }

    /// <summary>打开模型选择器，区分源文件 XML 与本程序的 JSON。解析失败时保留当前编辑会话。</summary>
    private async Task PickAndOpenModelAsync()
    {
        string operation = "打开模型";
        try
        {
            var picked = await _platformService.OpenTextFileAsync("打开模型或工作空间", ["*.pdm", "*.cdm", "*.ldm", "*.bpm", "*.oom", "*.prj", "*.rqm", "*.xsm", "*.eam", "*.dmm", "*.sws", "*.xml", "*.json"]);
            if (picked is { } file)
            {
                if (file.FileName.EndsWith(".sws", StringComparison.OrdinalIgnoreCase))
                {
                    await RestoreWorkspaceSwsAsync(file.Content, file.LocalPath is null ? null : Path.GetDirectoryName(file.LocalPath));
                }
                else
                {
                    OpenModelFile(file);
                }
            }
        }
        catch (Exception ex) { ShowFileError(operation, ex.Message); }
    }

    /// <summary>处理由操作系统或命令行交给桌面应用的模型文件。</summary>
    internal async Task OpenModelPathAsync(string path)
    {
        try
        {
            var fullPath = Path.GetFullPath(path);
            OpenModelFile((Path.GetFileName(fullPath), fullPath, await ReadModelFileAsync(fullPath)));
        }
        catch (Exception ex) { ShowFileError($"打开“{path}”", ex.Message); }
    }

    /// <summary>以共享只读方式加载模型，允许源文件工具继续持有写句柄。</summary>
    /// <param name="path">工作台将要解析的本地模型文件路径。</param>
    /// <returns>检测字节序标记后解码的模型文本，由调用方完成格式校验。</returns>
    private static async Task<string> ReadModelFileAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 4096, useAsync: true);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    /// <summary>根据当前文档的实际类型另存为对应的 文件。</summary>
    [RelayCommand]
    private async Task ExportNativeModelAsync()
    {
        if (!Workspace.HasDocuments) return;
        try
        {
            var doc = CurrentDocument;
            var (extension, xml) = BuildNativeExport(doc);
            var saved = await ExportTextFileAsync("另存为 XML 模型", $"{SanitizeFileName(doc.DisplayName)}.{extension}", extension, xml);
            if (saved is { } file) StatusMessage = $"已导出 {file.LocalPath ?? file.FileName}。";
        }
        catch (Exception ex) { ShowFileError("导出 XML 模型", ex.Message); }
    }

    /// <summary>选择模型的原生格式，并将导入模型上的编辑差异合入原生 XML。</summary>
    private (string Extension, string Xml) BuildNativeExport(ModelDocument document)
    {
        (string Extension, string Xml) Generate(ModelDocument doc) => doc.Kind switch
            {
                ModelKind.XmlSchema => ("xsm", XsmNativeFormat.Write(doc)),
                ModelKind.EnterpriseArchitecture => ("eam", EamNativeFormat.Write(doc)),
                ModelKind.Requirements => ("rqm", RqmNativeFormat.Write(doc)),
                ModelKind.DataMovement => ("dmm", DmmNativeFormat.Write(doc)),
                ModelKind.BusinessProcess => ("bpm", _multiFormatExporter.ExportBpmXml(doc)),
                ModelKind.ObjectOriented => ("oom", _multiFormatExporter.ExportOomXml(doc)),
                ModelKind.Logical => ("ldm", _multiFormatExporter.ExportLdmXml(doc)),
                ModelKind.Conceptual => ("cdm", _multiFormatExporter.ExportCdmXml(doc)),
                ModelKind.Project => ("prj", _multiFormatExporter.ExportPrjXml(doc)),
                _ => ("pdm", _pdmExporter.ExportToPdmXml(doc))
            };
        if (_nativeBaseline != null && _nativeContent != null && document.Kind == ModelKind.Project)
            return ("prj", ReferenceEquals(document, _nativeBaseline) ? _nativeContent :
                NativeProjectChanges.Apply(_nativeContent, _nativeBaseline, document));
        var exported = Generate(document);
        if (_nativeBaseline == null || _nativeContent == null || document.NativeModelXml != null) return exported;
        var before = Generate(_nativeBaseline);
        // ER 导出器默认写入首图引用，用户明确选择首图后两份 XML 投影可能完全相同。
        bool erModel = document.Kind is ModelKind.Conceptual or ModelKind.Logical or ModelKind.Physical;
        bool wasImplicit = erModel && _nativeBaseline.DefaultDiagramId is null;
        bool isImplicit = erModel && document.DefaultDiagramId is null;
        return (exported.Extension, before.Xml == exported.Xml && wasImplicit == isImplicit
            ? _nativeContent : new NativeXmlChanges(_nativeContent).Apply(before.Xml, exported.Xml, wasImplicit, isImplicit));
    }

    /// <summary>打开单模型文件，项目成员在加入工作区前登记到其 PRJ 条目。</summary>
    /// <param name="file">选择或读取到的模型文件。</param>
    /// <param name="projectMember">由当前 PRJ 打开文件时传入的项目条目快照，包含成员标识与实际登记位置。</param>
    /// <param name="showErrors">批量导入时由目录加载器汇总失败条目。</param>
    /// <returns>新打开或找到的会话，解析失败时返回空。</returns>
    private WorkbenchViewModel? OpenModelFile((string FileName, string? LocalPath, string Content) file,
        ProjectDocumentItem? projectMember = null, bool showErrors = true)
    {
        string operation = $"打开“{file.FileName}”";
        string? source = file.LocalPath ?? file.FileName;
        var existing = file.LocalPath == null ? null : Workspace.Documents.FirstOrDefault(doc =>
            !doc._isSharedWorkingCopy && string.Equals(doc._sourceFile, file.LocalPath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        if (existing != null)
        {
            if (projectMember != null)
            {
                existing._saveInNativeFormat = true;
                Workspace.RegisterProjectMember(this, projectMember, existing);
                Workspace.NotifyStructureChanged();
            }
            Workspace.Open(existing);
            return existing;
        }

        ModelDocument? model;
        List<ModelDiagnostic> diagnostics;
        string? writableJsonPath = null;
        switch (Path.GetExtension(file.FileName).ToLowerInvariant())
        {
            case ".json":
                DocumentLoadResult json = _serializer.DeserializeFromJson(file.Content);
                model = json.Document;
                diagnostics = json.Diagnostics;
                if (!json.IsFutureSchemaVersion) writableJsonPath = file.LocalPath;
                break;
            case ".pdm": case ".cdm": case ".ldm": case ".bpm": case ".oom": case ".prj": case ".rqm": case ".xsm": case ".eam": case ".dmm": case ".xml":
                PdmImportResult pd = _pdImporter.ImportFromXml(file.Content, file.FileName);
                model = pd.Document;
                diagnostics = pd.Diagnostics;
                break;
            default:
                if (showErrors) ShowFileError(operation, "无法识别该文件类型。请选择受支持的 XML 模型或 Modelyx JSON 文件。");
                return null;
        }
        if (model == null)
        {
            if (showErrors) ShowLoadFailure(operation, diagnostics);
            return null;
        }
        return OpenDocument(model, source, writableJsonPath, diagnostics, prepare: opened =>
        {
            if (writableJsonPath != null) opened._jsonContent = file.Content;
            if (projectMember != null) Workspace.RegisterProjectMember(this, projectMember, opened);
            if (!NativeExtensions.Contains(Path.GetExtension(file.FileName))) return;
            opened._nativeBaseline = opened.CurrentDocument;
            opened._nativeContent = file.Content;
            opened._nativePath = file.LocalPath;
            opened._saveInNativeFormat = projectMember != null || model.Kind == ModelKind.Project || file.LocalPath != null;
        });
    }

    /// <summary>保留完整诊断列表，在错误窗口中显示首个错误及修复建议。</summary>
    private void ShowLoadFailure(string operation, IEnumerable<ModelDiagnostic> diagnostics)
    {
        var details = diagnostics.ToList();
        _externalDiagnostics.Clear();
        _externalDiagnostics.AddRange(details);
        RefreshDiagnostics();
        IsBottomDrawerVisible = true;
        SelectedBottomTabIndex = 0;
        ModelDiagnostic? first = details.FirstOrDefault(x => x.Severity == DiagnosticSeverity.Error) ?? details.FirstOrDefault();
        string message = first == null ? "无法读取该模型。" : string.Join(Environment.NewLine,
            new[] { first.Message, first.Location, first.Suggestion }.Where(s => !string.IsNullOrWhiteSpace(s)));
        ShowFileError(operation, message);
    }

    /// <summary>显示可确认的错误。保存失败时保留所有编辑并取消此次关闭操作。</summary>
    private void ShowFileError(string operation, string message)
    {
        _afterCloseConfirmation = null;
        IsCloseConfirmation = false;
        FileMessageTitle = Localization.UiText.Format("OperationFailed", Localization.UiText.Translate(operation));
        FileMessageText = message;
        StatusMessage = FileMessageTitle;
        IsFileMessageOpen = true;
    }

    /// <summary>在导入、比较和逆向时将宿主文件读取失败呈现给用户，保留当前模型。</summary>
    private async Task<(string FileName, string? LocalPath, string Content)?> ReadTextFileAsync(string title, IReadOnlyList<string> patterns)
    {
        try { return await _platformService.OpenTextFileAsync(title, patterns); }
        catch (Exception ex) { ShowFileError(title, ex.Message); return null; }
    }

    /// <summary>导出目标不可写时保留工作台，显示宿主返回的错误详情。</summary>
    private async Task<(string FileName, string? LocalPath)?> ExportTextFileAsync(string title, string name, string extension, string content)
    {
        try { return await _platformService.SaveTextFileAsync(title, name, extension, content); }
        catch (Exception ex) { ShowFileError(title, ex.Message); return null; }
    }

    /// <summary>从窗口菜单关闭本模型，必要时先询问如何处理修改。</summary>
    [RelayCommand] private void CloseModel() => ConfirmClose(() => Workspace.Close(this));

    /// <summary>有编辑时保留当前文档，等待用户选择保存、放弃或取消。</summary>
    /// <param name="continuation">用户确认关闭后才可调用的后续操作。</param>
    internal void ConfirmClose(Action continuation)
    {
        // 正在写入时即使刚好撤销到旧保存点，写完后的磁盘内容仍可能与当前模型不同。
        if (IsSaveInProgress) { SetStatus("WaitForSave"); return; }
        if (!_session.IsDirty) { continuation(); return; }
        _afterCloseConfirmation = continuation;
        IsCloseConfirmation = true;
        FileMessageTitle = "保存修改";
        FileMessageText = Localization.UiText.Format("ConfirmSaveChanges", DocumentDisplayName);
        IsFileMessageOpen = true;
    }

    /// <summary>退出当前文件对话框，放弃尚未提交的新建表单或关闭请求。</summary>
    [RelayCommand]
    private void CancelFileDialog()
    {
        CancelProjectDirectorySelection();
        _afterCloseConfirmation = null;
        IsCreatingSharedModel = false;
        IsNewModelOpen = false;
        IsFileMessageOpen = false;
        IsCloseConfirmation = false;
    }

    /// <summary>用户明确放弃修改后执行所请求的关闭。</summary>
    [RelayCommand]
    private void DiscardAndClose()
    {
        if (IsSaveInProgress) { SetStatus("WaitForSave"); return; }
        var finish = _afterCloseConfirmation;
        CancelFileDialog();
        finish?.Invoke();
    }

    /// <summary>只有文件写入成功才关闭文档，文件选择器取消或写入失败均保留编辑器。</summary>
    [RelayCommand]
    private async Task SaveAndCloseAsync()
    {
        if (await TrySaveModelAsync(false)) DiscardAndClose();
    }

    /// <summary>强制选择保存目的地，成功后更新当前文档绑定的 JSON 路径。</summary>
    [RelayCommand] private async Task SaveModelAsAsync() => await TrySaveModelAsync(true);

    /// <summary>打开与菜单对应的输出页，保留模型及画布选区。</summary>
    [RelayCommand]
    private void ShowOutputPage(string index)
    {
        if (!int.TryParse(index, out int tab)) return;
        IsBottomDrawerVisible = true;
        SelectedBottomTabIndex = tab;
    }
}
