using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Analysis;
using Modeling.Application.CodeGen;
using Modeling.Application.Commands;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Application.Diff;
using Modeling.Application.Export;
using Modeling.Application.Reporting;
using Modeling.Application.Samples;
using Modeling.Application.Sessions;
using Modeling.Application.Templates;
using Modeling.Application.Transform;
using Modeling.Application.Validation;
using Modeling.Application.Versioning;
using Modeling.Database.Dialects;
using Modeling.Database.Migrations;
using Modeling.Database.ReverseEngineering;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Configuration;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.EnterpriseArchitecture;
using Modeling.Domain.Extensions;
using Modeling.Domain.Glossary;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Requirements;
using Modeling.Domain.Shared;
using Modeling.Domain.Versioning;
using Modeling.Domain.XmlSchema;
using Modeling.Persistence.Serialization;
using Modeling.Persistence.Storage;
using Modeling.ModelXml.Export;
using Modeling.ModelXml.Parsing;
using Modeling.ModelXml.Samples;
using Modeling.Workbench.Canvas;
using Modeling.Workbench.Services;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 全模型跨平台工作台主 ViewModel，统一协调 CDM、LDM、PDM（含视图/触发器/存储过程）、
/// BPM 泳道流程图、OOM UML 类图、PRJ 多模型依赖图、多语言代码生成、多方言 DDL、SQL 逆向、多格式导入、
/// 跨模型血缘影响分析与 HTML/Markdown 工程报表输出。
/// </summary>
public sealed partial class WorkbenchViewModel : ObservableObject
{
    private readonly DocumentSession _session;
    private readonly IModelValidator _validator;
    private readonly IDocumentSerializer _serializer;
    private readonly AtomicFileDocumentStorage _fileStorage;
    // 仅本机就地保存需要原始 JSON。浏览器下载和无路径文档不保留额外副本。
    private string? _jsonContent;
    private readonly DdlGeneratorRegistry _ddlRegistry;
    private readonly IDatabaseCatalogReader _catalogReader;
    private readonly IModelXmlImporter _pdImporter;
    private readonly IModelDiffService _diffService;
    private readonly IConceptualToLogicalTransformer _cdmToLdmTransformer;
    private readonly ILogicalToPhysicalTransformer _ldmToPdmTransformer;
    private readonly IPhysicalToOomTransformer _pdmToOomTransformer;
    private readonly IOomCodeGenerator _codeGenerator;
    private readonly IImpactAnalysisService _impactService;
    private readonly IModelReportGenerator _reportGenerator;
    private readonly IXsdSchemaGenerator _xsdGenerator;
    private readonly IPdmXmlExporter _pdmExporter;
    private readonly IModelVersionService _versionService;
    private readonly IMigrationDdlGenerator _migrationDdlGenerator;
    private readonly IThreeWayMergeService _threeWayMergeService;
    private readonly IPhysicalToLogicalReverseSyncService _reverseSyncService;
    private readonly ITemplateEngineService _templateEngine;
    private readonly IDiagramSvgExporter _svgExporter;
    private readonly IMultiFormatXmlExporter _multiFormatExporter;
    private readonly IWorkbenchPlatformService _platformService;
    private readonly ILiveDatabaseCatalogReader? _liveDatabaseCatalogReader;

    private readonly List<ModelDiagnostic> _externalDiagnostics = [];
    private IReadOnlyList<string> _multiSelectedSymbolIds = [];
    private ModelDocument? _diffBaselineDocument;
    private int _viewportTokenCounter;
    private bool _suppressSelectionSideEffects;

    /// <summary>
    /// 使用平台服务与可选实库目录读取器初始化全模型工作台主 ViewModel 并装配所有领域/基础设施服务。
    /// </summary>
    /// <param name="platformService">跨平台文件、剪贴板与主题切换服务。</param>
    /// <param name="liveDatabaseCatalogReader">可选的实时数据库只读目录读取适配器。</param>
    public WorkbenchViewModel(
        IWorkbenchPlatformService platformService,
        ILiveDatabaseCatalogReader? liveDatabaseCatalogReader = null)
        : this(platformService, liveDatabaseCatalogReader, new ModelWorkspaceViewModel(), SampleModelFactory.CreateEnterpriseSampleDocument())
    {
        Workspace.Open(this);
        StatusMessage = "已打开企业示例。可从文件菜单新建或打开其他模型。";
    }

    /// <summary>为同一个窗口内的一个文档建立独立会话和工具状态。</summary>
    /// <param name="platformService">当前宿主的文件、剪贴板与主题服务。</param>
    /// <param name="liveDatabaseCatalogReader">当前宿主可用的数据库目录读取器。</param>
    /// <param name="workspace">拥有此文档的工作区。</param>
    /// <param name="document">要打开的模型。</param>
    /// <param name="isNew">新建和转换生成的模型尚未保存，首次关闭前需要提醒用户。</param>
    private WorkbenchViewModel(IWorkbenchPlatformService platformService, ILiveDatabaseCatalogReader? liveDatabaseCatalogReader,
        ModelWorkspaceViewModel workspace, ModelDocument document, bool isNew = false)
    {
        Workspace = workspace;
        _platformService = platformService ?? throw new ArgumentNullException(nameof(platformService));
        _liveDatabaseCatalogReader = liveDatabaseCatalogReader;
        _validator = new ModelValidator();
        _serializer = new JsonDocumentSerializer();
        _fileStorage = new AtomicFileDocumentStorage(_serializer);
        _ddlRegistry = new DdlGeneratorRegistry(_validator);
        _catalogReader = new SqlScriptCatalogReader();
        _pdImporter = new MultiModelXmlImporter();
        _diffService = new ModelDiffService();
        _cdmToLdmTransformer = new ConceptualToLogicalTransformer();
        _ldmToPdmTransformer = new LogicalToPhysicalTransformer();
        _pdmToOomTransformer = new PhysicalToOomTransformer();
        _codeGenerator = new OomCodeGenerator();
        _impactService = new ImpactAnalysisService();
        _reportGenerator = new ModelReportGenerator(_validator);
        _xsdGenerator = new XsdSchemaGenerator();
        _pdmExporter = new PdmXmlExporter();
        _versionService = new ModelVersionService(_serializer, _diffService);
        _migrationDdlGenerator = new MigrationDdlGenerator();
        _threeWayMergeService = new ThreeWayMergeService();
        _reverseSyncService = new PhysicalToLogicalReverseSyncService();
        _templateEngine = new TemplateEngineService();
        _svgExporter = new DiagramSvgExporter();
        _multiFormatExporter = new MultiFormatXmlExporter();

        _session = new DocumentSession(document, isNew);
        _session.DocumentChanged += OnSessionDocumentChanged;
        PrintPreview = new DiagramPrintViewModel(_session, _platformService);
        InheritWorkspaceTheme();

        AvailableDialects = Enum.GetValues<DatabaseDialectKind>();
        AvailableUserRoles = ["Admin", "Architect", "Reviewer"];
        AvailableLogicalTypes = Enum.GetValues<LogicalDataType>();
        AvailableReferentialActions = Enum.GetValues<ReferentialAction>();
        AvailableSortDirections = Enum.GetValues<IndexSortDirection>();
        AvailableCodeLanguages = Enum.GetValues<TargetCodeLanguage>();
        AvailableReportFormats = Enum.GetValues<ReportFormat>();
        AvailableOomClassifierKinds = Enum.GetValues<OomClassifierKind>().Where(k => k is not (OomClassifierKind.Actor or OomClassifierKind.UseCase)).ToArray();
        AvailableOomRelationKinds = Enum.GetValues<OomRelationKind>().Where(k => k is not (OomRelationKind.Include or OomRelationKind.Extend or OomRelationKind.UseCaseAssociation)).ToArray();
        AvailableEamLayers = Enum.GetValues<EamLayerKind>();

        RefreshAllProjections();
        RebuildToolbox();
        SelectFirstAvailableTable();
        StatusMessage = "就绪";
    }

    /// <summary>获取图纸页面设置与分页打印/PDF 导出子 ViewModel。</summary>
    public DiagramPrintViewModel PrintPreview { get; }

    /// <summary>获取当前宿主是否已注入可用的实时数据库只读目录读取适配器。</summary>
    public bool CanReadLiveCatalog => _liveDatabaseCatalogReader is not null;

    /// <summary>获取或设置实库逆向时的架构筛选名称。</summary>
    [ObservableProperty] private string _catalogSchema = "dbo";

    /// <summary>浏览器和桌面共享可用的目录类型，独立于目标建模方言。</summary>
    public IReadOnlyList<DatabaseDialectKind> CatalogDialects { get; } =
        [DatabaseDialectKind.SqlServer, DatabaseDialectKind.PostgreSql, DatabaseDialectKind.MySql];

    /// <summary>切换驱动即清空凭据，防止将上一个网关的密钥交给另一个端点。</summary>
    [ObservableProperty] private DatabaseDialectKind _catalogDialect = DatabaseDialectKind.SqlServer;
    partial void OnCatalogDialectChanged(DatabaseDialectKind value)
    {
        CatalogConnectionString = "";
        CatalogSchema = value switch { DatabaseDialectKind.SqlServer => "dbo", DatabaseDialectKind.PostgreSql => "public", _ => "" };
    }

    /// <summary>获取或设置实库逆向的临时只读连接字符串（读取完成后立即清空，绝不写入模型文件）。</summary>
    [ObservableProperty] private string _catalogConnectionString = string.Empty;

    /// <summary>获取可选目标数据库方言列表。</summary>
    public IReadOnlyList<DatabaseDialectKind> AvailableDialects { get; }

    /// <summary>获取可选逻辑数据类型列表。</summary>
    public IReadOnlyList<LogicalDataType> AvailableLogicalTypes { get; }

    /// <summary>获取可选外键引用完整性动作列表。</summary>
    public IReadOnlyList<ReferentialAction> AvailableReferentialActions { get; }

    /// <summary>获取可选索引排序方向列表。</summary>
    public IReadOnlyList<IndexSortDirection> AvailableSortDirections { get; }

    /// <summary>获取 OOM 代码生成可选编程语言列表。</summary>
    public IReadOnlyList<TargetCodeLanguage> AvailableCodeLanguages { get; }

    /// <summary>获取模型设计报表可选格式列表。</summary>
    public IReadOnlyList<ReportFormat> AvailableReportFormats { get; }

    /// <summary>获取 UML 分类器种类列表。</summary>
    public IReadOnlyList<OomClassifierKind> AvailableOomClassifierKinds { get; }

    /// <summary>获取 UML 关系种类列表。</summary>
    public IReadOnlyList<OomRelationKind> AvailableOomRelationKinds { get; }

    /// <summary>获取企业架构 EAM 分层枚举列表。</summary>
    public IReadOnlyList<EamLayerKind> AvailableEamLayers { get; }

    /// <summary>获取仓库 RBAC 角色列表（Admin / Architect / Reviewer）。</summary>
    public IReadOnlyList<string> AvailableUserRoles { get; }

    /// <summary>获取物理数据库序列集合。</summary>
    public ObservableCollection<DatabaseSequence> Sequences { get; } = [];

    /// <summary>获取业务词汇表（GLM）术语集合。</summary>
    public ObservableCollection<GlossaryTerm> GlossaryTerms { get; } = [];

    /// <summary>获取元模型扩展（.xem）定义集合。</summary>
    public ObservableCollection<MetamodelExtension> MetamodelExtensions { get; } = [];

    /// <summary>获取或设置当前图纸显示偏好对象（传递给画布）。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UsesCrowFootNotation)), NotifyPropertyChangedFor(nameof(RelationshipNotationLabel)), NotifyPropertyChangedFor(nameof(UsesDirectRelationshipLines))]
    [NotifyPropertyChangedFor(nameof(ShowEntityAttributeNames), nameof(ShowEntityAttributeCodes), nameof(ShowEntityAttributeTypes),
        nameof(ShowEntityAttributeKeys), nameof(ShowEntityAttributeMandatory))]
    private DiagramDisplayPreferences _canvasDisplayPreferences = new();

    /// <summary>获取或设置画布视图导航命令令牌（FitAll / ActualSize / Back / Forward）。</summary>
    [ObservableProperty] private string? _viewportActionToken;

    /// <summary>获取或设置差异比较自动生成的增量 ALTER TABLE 迁移脚本。</summary>
    [ObservableProperty] private string _migrationDdlPreview = "-- 在执行差异比较或历史版本对比后，此处自动生成增量 ALTER TABLE 迁移脚本。";

    /// <summary>获取或设置三方分支合并结果摘要。</summary>
    [ObservableProperty] private string _threeWayMergeSummary = "尚未执行三方分支合并。";

    /// <summary>获取或设置仓库当前活动分支名称。</summary>
    [ObservableProperty] private string _activeBranch = "main";

    /// <summary>获取或设置新建或切换目标分支名输入。</summary>
    [ObservableProperty] private string _newBranchName = "feature/v2";

    /// <summary>获取或设置当前签出锁定状态提示。</summary>
    [ObservableProperty] private string _checkOutLockStatus = "未锁定（可签出）";

    /// <summary>获取或设置当前仓库用户角色（Admin / Architect / Reviewer）。</summary>
    [ObservableProperty] private string _currentUserRole = "Architect";

    /// <summary>获取或设置新物理序列名称输入。</summary>
    [ObservableProperty] private string _newSequenceName = string.Empty;

    /// <summary>获取或设置新表级检查约束名称输入。</summary>
    [ObservableProperty] private string _newCheckConstraintName = string.Empty;

    /// <summary>获取或设置新表级检查约束 SQL 表达式输入。</summary>
    [ObservableProperty] private string _newCheckConstraintExpr = string.Empty;

    /// <summary>获取或设置选中表的包路径（PackageName）。</summary>
    [ObservableProperty] private string _editTablePackageName = string.Empty;

    /// <summary>获取或设置选中表的物理表空间名。</summary>
    [ObservableProperty] private string _editTableTablespace = string.Empty;

    /// <summary>获取或设置新 GLM 业务术语中文名。</summary>
    [ObservableProperty] private string _newGlossaryName = string.Empty;

    /// <summary>获取或设置新 GLM 业务术语标准英文编码。</summary>
    [ObservableProperty] private string _newGlossaryCode = string.Empty;

    /// <summary>获取或设置新 GLM 业务术语分类。</summary>
    [ObservableProperty] private string _newGlossaryCategory = "业务";

    /// <summary>获取或设置新 .xem 元模型扩展名称。</summary>
    [ObservableProperty] private string _newExtName = string.Empty;

    /// <summary>获取或设置新 .xem 元模型扩展目标元类。</summary>
    [ObservableProperty] private string _newExtMetaclass = "Table";

    /// <summary>获取或设置新 .xem 元模型扩展构造型。</summary>
    [ObservableProperty] private string _newExtStereotype = "«PII»";

    /// <summary>获取或设置新 .xem 元模型扩展属性名。</summary>
    [ObservableProperty] private string _newExtAttrName = "SensitivityLevel";

    /// <summary>获取或设置当前编辑的 GTL 模板名称。</summary>
    [ObservableProperty] private string _editGtlTemplateName = "GTL 示例：表清单与列字典生成器";

    /// <summary>获取或设置当前编辑的 GTL 模板脚本正文。</summary>
    [ObservableProperty] private string _editGtlTemplateBody = string.Empty;

    /// <summary>获取或设置 GTL 模板实时求值结果。</summary>
    [ObservableProperty] private string _gtlTemplateOutput = string.Empty;

    /// <summary>获取或设置画布选中对象快速内联重命名输入框文本。</summary>
    [ObservableProperty] private string _inlineRenameText = string.Empty;

    /// <summary>获取右侧 工具箱分组集合。</summary>
    public ObservableCollection<ToolboxGroupViewModel> ToolboxGroups { get; } = [];

    /// <summary>获取左侧树形对象浏览器根节点集合（工作区 → 模型 → 图纸/表→列/键/索引/CDM/LDM/BPM/OOM/XSM/EAM/RQM）。</summary>
    public ObservableCollection<BrowserTreeNodeViewModel> BrowserTreeRoots { get; } = [];

    /// <summary>获取需求管理矩阵（RQM）条目集合。</summary>
    public ObservableCollection<RequirementItemViewModel> Requirements { get; } = [];

    /// <summary>获取模型本地仓库（Repository）签入版本历史列表。</summary>
    public ObservableCollection<RevisionItemViewModel> Revisions { get; } = [];

    /// <summary>获取或设置右侧工具箱当前激活的画布工具模式。</summary>
    [ObservableProperty] private CanvasToolMode _activeTool = CanvasToolMode.Pointer;

    /// <summary>获取或设置右侧工具箱是否为图标网格视图（false 表示图标+中文名称列表视图）。</summary>
    [ObservableProperty] private bool _isToolboxGridMode = true;

    /// <summary>获取或设置右侧工具箱是否可见。</summary>
    [ObservableProperty] private bool _isToolboxVisible = true;

    /// <summary>获取或设置左侧对象浏览器是否可见。</summary>
    [ObservableProperty] private bool _isBrowserVisible = true;

    /// <summary>获取或设置最右侧详细属性检查器是否展开（默认收起以最大化画布绘制区域，双击图元自动展开）。</summary>
    [ObservableProperty] private bool _isInspectorVisible;

    /// <summary>获取或设置底部输出与工程抽屉面板是否展开。</summary>
    [ObservableProperty] private bool _isBottomDrawerVisible = true;

    /// <summary>获取或设置画布自由符号与批注渲染快照列表。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasAnnotationItem> _canvasAnnotations = [];

    /// <summary>获取或设置画布批注虚线连接线渲染快照列表。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasNoteLinkItem> _canvasNoteLinks = [];

    /// <summary>获取或设置左侧树形对象浏览器当前选中节点。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanShowObjectProperties))] private BrowserTreeNodeViewModel? _selectedBrowserTreeNode;

    /// <summary>获取或设置当前选中的自由符号/批注标识。</summary>
    [ObservableProperty] private string? _selectedAnnotationId;

    /// <summary>获取或设置当前是否选中自由符号或批注。</summary>
    [ObservableProperty] private bool _hasSelectedAnnotation;

    /// <summary>获取或设置编辑中的批注/自由符号标题。</summary>
    [ObservableProperty] private string _editAnnotationTitle = string.Empty;

    /// <summary>获取或设置编辑中的批注/自由符号正文。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(AnnotationStatsText))] private string _editAnnotationText = string.Empty;

    /// <summary>获取或设置编辑中的批注填充色。</summary>
    [ObservableProperty] private string _editAnnotationFillColor = "#FFFBE6";

    /// <summary>获取或设置编辑中的批注描边色。</summary>
    [ObservableProperty] private string _editAnnotationStrokeColor = "#FAAD14";

    /// <summary>获取或设置多选计数（用于对齐分布工具栏启用提示）。</summary>
    [ObservableProperty] private int _multiSelectedCount;

    /// <summary>获取或设置实时生成的 W3C XSD XML Schema 预览文本。</summary>
    [ObservableProperty] private string _xsdPreviewText = string.Empty;

    /// <summary>获取或设置新建 RQM 需求编号。</summary>
    [ObservableProperty] private string _newRequirementCode = string.Empty;

    /// <summary>获取或设置新建 RQM 需求标题。</summary>
    [ObservableProperty] private string _newRequirementTitle = string.Empty;

    /// <summary>获取或设置新建 RQM 需求说明。</summary>
    [ObservableProperty] private string _newRequirementDescription = string.Empty;

    /// <summary>获取或设置新建 RQM 需求优先级。</summary>
    [ObservableProperty] private string _newRequirementPriority = "高";

    /// <summary>获取或设置新建 RQM 需求负责人。</summary>
    [ObservableProperty] private string _newRequirementOwner = "架构组";

    /// <summary>获取或设置新建 EAM 节点的默认架构分层。</summary>
    [ObservableProperty] private EamLayerKind _newEamLayer = EamLayerKind.Application;

    /// <summary>获取或设置当前编辑的 DBMS 配置（.xdb）名称。</summary>
    [ObservableProperty] private string _editDbmsProfileName = "企业 SQL Server 2022 标准规范 (.xdb)";

    /// <summary>获取或设置当前编辑的 DBMS 主键命名模板。</summary>
    [ObservableProperty] private string _editDbmsPkTemplate = "PK_{Table}";

    /// <summary>获取或设置当前编辑的 DBMS 外键命名模板。</summary>
    [ObservableProperty] private string _editDbmsFkTemplate = "FK_{Child}_{Parent}";

    /// <summary>获取或设置当前编辑的 DBMS 类型映射规则文本（每行格式：逻辑类型=物理类型模板）。</summary>
    [ObservableProperty] private string _editDbmsTypeMappingsText = string.Empty;

    /// <summary>获取或设置仓库签入版本号输入框。</summary>
    [ObservableProperty] private string _newRevisionLabel = string.Empty;

    /// <summary>获取或设置仓库签入提交说明输入框。</summary>
    [ObservableProperty] private string _newRevisionMessage = string.Empty;

    /// <summary>获取或设置仓库签入作者。</summary>
    [ObservableProperty] private string _newRevisionAuthor = "Architect";

    /// <summary>获取全部图纸切换项集合。</summary>
    public ObservableCollection<DiagramTabViewModel> Diagrams { get; } = [];

    /// <summary>获取左侧搜索过滤后的全模型资源浏览器集合。</summary>
    public ObservableCollection<ExplorerItemViewModel> ExplorerItems { get; } = [];

    /// <summary>获取全部物理表集合。</summary>
    public ObservableCollection<Table> AllTables { get; } = [];

    /// <summary>获取全部概念实体集合（供 CDM 建关系下拉选择）。</summary>
    public ObservableCollection<ConceptualEntity> AllConceptualEntities { get; } = [];

    /// <summary>获取全部共享数据项集合（供 CDM 实体绑定 DataItem）。</summary>
    public ObservableCollection<DataItem> AllDataItems { get; } = [];

    /// <summary>获取全部 BPM 泳道集合。</summary>
    public ObservableCollection<BpmLane> AllBpmLanes { get; } = [];

    /// <summary>获取全部 BPM 流程节点集合（供新建流程连线选择）。</summary>
    public ObservableCollection<BpmNode> AllBpmNodes { get; } = [];

    /// <summary>获取全部 OOM 分类器集合（供新建 UML 关系选择）。</summary>
    public ObservableCollection<OomClassifier> AllOomClassifiers { get; } = [];

    /// <summary>获取当前选中物理表的列列表。</summary>
    public ObservableCollection<ColumnItemViewModel> SelectedTableColumns { get; } = [];

    /// <summary>获取当前选中物理表的候选键约束列表。</summary>
    public ObservableCollection<KeyItemViewModel> SelectedTableKeys { get; } = [];

    /// <summary>获取当前选中物理表的物理索引列表。</summary>
    public ObservableCollection<IndexItemViewModel> SelectedTableIndexes { get; } = [];

    /// <summary>获取全部物理外键列表。</summary>
    public ObservableCollection<ForeignKeyItemViewModel> ForeignKeys { get; } = [];

    /// <summary>获取全部逻辑实体列表。</summary>
    public ObservableCollection<LogicalEntityItemViewModel> LogicalEntities { get; } = [];

    /// <summary>获取实时全模型校验与导入诊断集合。</summary>
    public ObservableCollection<DiagnosticItemViewModel> Diagnostics { get; } = [];

    /// <summary>获取差异比较预览条目集合。</summary>
    public ObservableCollection<DiffItemViewModel> DiffItems { get; } = [];

    /// <summary>获取当前选中对象的跨模型影响分析条目集合。</summary>
    public ObservableCollection<ImpactItemViewModel> ImpactItems { get; } = [];

    /// <summary>获取或设置文档显示名称。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanvasTitleBlockText))] private string _documentDisplayName = string.Empty;

    /// <summary>获取或设置当前目标数据库方言。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanvasTitleBlockText))] private DatabaseDialectKind _selectedDialect = DatabaseDialectKind.SqlServer;

    /// <summary>获取或设置目标方言版本字符串。</summary>
    [ObservableProperty] private string _dialectVersion = "2022";

    /// <summary>获取或设置是否启用 AtomUI 暗色主题。</summary>
    [ObservableProperty] private bool _isDarkMode;

    /// <summary>获取或设置当前活动图纸标识。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ActiveDiagramNavigation)), NotifyPropertyChangedFor(nameof(ZoomLevel)), NotifyPropertyChangedFor(nameof(ZoomPercentText))]
    private string? _activeDiagramId;

    /// <summary>获取或设置当前活动图纸类型。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRelationshipNotation), nameof(HasEntityAttributeDisplay))]
    private DiagramKind _activeDiagramKind = DiagramKind.PhysicalEr;

    /// <summary>获取或设置当前选中的图纸页签项。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanvasTitleBlockText))] private DiagramTabViewModel? _selectedDiagramTab;

    /// <summary>获取或设置左侧对象浏览器搜索关键词。</summary>
    [ObservableProperty] private string _searchText = string.Empty;

    /// <summary>获取或设置左侧对象浏览器当前选中项。</summary>
    [ObservableProperty] private ExplorerItemViewModel? _selectedExplorerItem;

    /// <summary>获取或设置画布 PDM 表节点快照列表。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasTableNode> _canvasNodes = [];

    /// <summary>获取或设置画布 PDM 外键连线快照列表。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasForeignKeyEdge> _canvasEdges = [];

    /// <summary>获取或设置画布 BPM 泳道背景列表。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasLaneBand> _canvasLanes = [];

    /// <summary>获取或设置画布通用多模型节点快照列表（CDM/LDM/View/BPM/OOM/PRJ）。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasShapeNode> _canvasShapeNodes = [];

    /// <summary>当前图纸导入的时序交互外框与组合片段。</summary>
    [ObservableProperty] private IReadOnlyList<DiagramSequenceFrame> _canvasSequenceFrames = [];

    /// <summary>获取或设置画布通用多模型连线快照列表。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasGenericEdge> _canvasGenericEdges = [];

    /// <summary>获取或设置画布缩放倍率。</summary>
    public double ZoomLevel
    {
        get => ActiveDiagramNavigation.Viewport.Zoom;
        set => ActiveDiagramNavigation.SetZoom(value);
    }

    private readonly Dictionary<string, DiagramNavigation> _diagramNavigation = new(StringComparer.Ordinal);

    /// <summary>当前工作台按图纸保存视角和历史。即使两个文档使用相同的图纸标识，也各自独立。</summary>
    public DiagramNavigation ActiveDiagramNavigation
    {
        get
        {
            string key = ActiveDiagramId ?? string.Empty;
            if (!_diagramNavigation.TryGetValue(key, out DiagramNavigation? navigation))
            {
                navigation = new DiagramNavigation(_session.Document.FindDiagram(key)?.Kind == DiagramKind.UmlSequence);
                navigation.PropertyChanged += (_, _) =>
                {
                    if (key != (ActiveDiagramId ?? string.Empty)) return;
                    OnPropertyChanged(nameof(ZoomLevel));
                    OnPropertyChanged(nameof(ZoomPercentText));
                };
                _diagramNavigation.Add(key, navigation);
            }
            return navigation;
        }
    }

    /// <summary>获取或设置当前选中图形符号标识。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanShowObjectProperties))] private string? _selectedSymbolId;

    /// <summary>获取或设置当前选中物理表标识。</summary>
    [ObservableProperty] private string? _selectedTableId;

    /// <summary>获取或设置当前选中概念实体标识。</summary>
    [ObservableProperty] private string? _selectedCdmEntityId;

    /// <summary>获取或设置当前选中 BPM 流程节点标识。</summary>
    [ObservableProperty] private string? _selectedBpmNodeId;

    /// <summary>获取或设置当前选中 OOM 分类器标识。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedUseCaseObject)), NotifyPropertyChangedFor(nameof(HasSelectedClassObject))] private string? _selectedOomClassifierId;

    /// <summary>获取或设置当前选中外键或连线标识。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanShowObjectProperties))] private string? _selectedForeignKeyId;

    /// <summary>获取或设置右侧当前激活的上下文检查器模式（None / Table / CdmEntity / BpmNode / OomClassifier）。</summary>
    [ObservableProperty] private string _inspectorMode = "None";

    /// <summary>获取或设置是否选中了物理表。</summary>
    [ObservableProperty] private bool _hasSelectedTable;

    /// <summary>获取或设置是否选中了概念实体。</summary>
    [ObservableProperty] private bool _hasSelectedCdmEntity;

    /// <summary>获取或设置是否选中了 BPM 流程节点。</summary>
    [ObservableProperty] private bool _hasSelectedBpmNode;

    /// <summary>获取或设置是否选中了 OOM 分类器。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedUseCaseObject)), NotifyPropertyChangedFor(nameof(HasSelectedClassObject))] private bool _hasSelectedOomClassifier;

    /// <summary>参与者和用例各有专属属性页，侧栏只显示适用的操作。</summary>
    public bool HasSelectedUseCaseObject => HasSelectedOomClassifier && SelectedOomClassifierId is { } id
        && CurrentDocument.FindOomClassifier(id)?.Kind is OomClassifierKind.Actor or OomClassifierKind.UseCase;
    public bool HasSelectedClassObject => HasSelectedOomClassifier && !HasSelectedUseCaseObject;

    // --- PDM 表与列属性表单 ---
    /// <summary>获取或设置表显示名。</summary>
    [ObservableProperty] private string _editTableDisplayName = string.Empty;
    /// <summary>获取或设置表物理标识符。</summary>
    [ObservableProperty] private string _editTableCode = string.Empty;
    /// <summary>获取或设置表所属架构。</summary>
    [ObservableProperty] private string _editTableSchema = "dbo";
    /// <summary>获取或设置表注释。</summary>
    [ObservableProperty] private string _editTableComment = string.Empty;
    /// <summary>获取或设置表溯源信息。</summary>
    [ObservableProperty] private string _selectedTableTraceText = string.Empty;
    /// <summary>获取或设置待确认删除表的级联影响对象。</summary>
    [ObservableProperty] private TableDeletionImpact? _pendingDeletionImpact;
    /// <summary>获取或设置待确认删除提示文本。</summary>
    [ObservableProperty] private string _pendingDeletionSummary = string.Empty;
    /// <summary>获取或设置当前选中列视图项。</summary>
    [ObservableProperty] private ColumnItemViewModel? _selectedColumnItem;
    /// <summary>获取或设置列显示名。</summary>
    [ObservableProperty] private string _editColumnDisplayName = string.Empty;
    /// <summary>获取或设置列编码。</summary>
    [ObservableProperty] private string _editColumnCode = string.Empty;
    /// <summary>获取或设置列逻辑类型。</summary>
    [ObservableProperty] private LogicalDataType _editColumnType = LogicalDataType.NVarChar;
    /// <summary>获取或设置列长度。</summary>
    [ObservableProperty] private string _editColumnLength = "64";
    /// <summary>获取或设置列精度。</summary>
    [ObservableProperty] private string _editColumnPrecision = string.Empty;
    /// <summary>获取或设置列小数位。</summary>
    [ObservableProperty] private string _editColumnScale = string.Empty;
    /// <summary>获取或设置列可空开关。</summary>
    [ObservableProperty] private bool _editColumnNullable = true;
    /// <summary>获取或设置列自增开关。</summary>
    [ObservableProperty] private bool _editColumnIdentity;
    /// <summary>获取或设置列默认值。</summary>
    [ObservableProperty] private string _editColumnDefaultValue = string.Empty;
    /// <summary>获取或设置列注释。</summary>
    [ObservableProperty] private string _editColumnComment = string.Empty;
    /// <summary>获取或设置新建物理索引是否唯一。</summary>
    [ObservableProperty] private bool _newIndexIsUnique;
    /// <summary>获取或设置新建物理索引排序方向。</summary>
    [ObservableProperty] private IndexSortDirection _newIndexSortDirection = IndexSortDirection.Ascending;
    /// <summary>获取或设置新建外键目标父表。</summary>
    [ObservableProperty] private Table? _newFkParentTable;
    /// <summary>获取或设置新建外键约束名。</summary>
    [ObservableProperty] private string _newFkConstraintName = string.Empty;
    /// <summary>获取或设置新建外键更新规则。</summary>
    [ObservableProperty] private ReferentialAction _newFkUpdateAction = ReferentialAction.NoAction;
    /// <summary>获取或设置新建外键删除规则。</summary>
    [ObservableProperty] private ReferentialAction _newFkDeleteAction = ReferentialAction.Cascade;

    // --- CDM 概念实体编辑表单 ---
    /// <summary>获取或设置概念实体显示名。</summary>
    [ObservableProperty] private string _editCdmDisplayName = string.Empty;
    /// <summary>获取或设置概念实体编码。</summary>
    [ObservableProperty] private string _editCdmCode = string.Empty;
    /// <summary>获取或设置概念实体注释。</summary>
    [ObservableProperty] private string _editCdmComment = string.Empty;
    /// <summary>获取或设置新增数据项显示名。</summary>
    [ObservableProperty] private string _newDataItemName = string.Empty;
    /// <summary>获取或设置新增数据项编码。</summary>
    [ObservableProperty] private string _newDataItemCode = string.Empty;
    /// <summary>获取或设置 CDM 建立关系时的对端概念实体。</summary>
    [ObservableProperty] private ConceptualEntity? _newCdmRelationTarget;
    /// <summary>获取或设置 CDM 新建关系是否为 M:N 多对多关系。</summary>
    [ObservableProperty] private bool _newCdmRelationIsManyToMany = true;
    /// <summary>获取或设置 CDM 新建关系名称。</summary>
    [ObservableProperty] private string _newCdmRelationName = string.Empty;

    // --- BPM 流程节点编辑表单 ---
    /// <summary>获取或设置 BPM 节点名称。</summary>
    [ObservableProperty] private string _editBpmNodeName = string.Empty;
    /// <summary>获取或设置 BPM 节点类型描述。</summary>
    [ObservableProperty] private string _editBpmNodeKindText = string.Empty;
    /// <summary>获取或设置 BPM 节点执行角色。</summary>
    [ObservableProperty] private string _editBpmNodePerformer = string.Empty;
    /// <summary>获取或设置 BPM 节点业务描述。</summary>
    [ObservableProperty] private string _editBpmNodeDescription = string.Empty;
    /// <summary>获取或设置 BPM 节点所属泳道。</summary>
    [ObservableProperty] private BpmLane? _editBpmNodeLane;
    /// <summary>获取或设置新建 BPM 流程连线的目标节点。</summary>
    [ObservableProperty] private BpmNode? _newBpmFlowTarget;
    /// <summary>获取或设置新建 BPM 流程连线条件标签。</summary>
    [ObservableProperty] private string _newBpmFlowLabel = string.Empty;
    /// <summary>获取或设置新建 BPM 连线是否为资源/数据流（虚线）。</summary>
    [ObservableProperty] private bool _newBpmFlowIsResource;

    // --- OOM UML 分类器编辑表单 ---
    /// <summary>获取或设置 OOM 类名。</summary>
    [ObservableProperty] private string _editOomName = string.Empty;
    /// <summary>获取或设置 OOM 显示名。</summary>
    [ObservableProperty] private string _editOomDisplayName = string.Empty;
    /// <summary>获取或设置 OOM 命名空间。</summary>
    [ObservableProperty] private string _editOomNamespace = "Enterprise.Domain";
    /// <summary>获取或设置 OOM 分类器种类。</summary>
    [ObservableProperty] private OomClassifierKind _editOomKind = OomClassifierKind.Class;
    /// <summary>获取或设置 OOM 注释。</summary>
    [ObservableProperty] private string _editOomComment = string.Empty;
    /// <summary>获取或设置新增 UML 属性名。</summary>
    [ObservableProperty] private string _newOomAttrName = string.Empty;
    /// <summary>获取或设置新增 UML 属性类型。</summary>
    [ObservableProperty] private string _newOomAttrType = "string";
    /// <summary>获取或设置新增 UML 方法名。</summary>
    [ObservableProperty] private string _newOomOpName = string.Empty;
    /// <summary>获取或设置新增 UML 方法返回类型。</summary>
    [ObservableProperty] private string _newOomOpReturnType = "void";
    /// <summary>获取或设置新建 UML 关系的目标分类器。</summary>
    [ObservableProperty] private OomClassifier? _newOomRelTarget;
    /// <summary>获取或设置新建 UML 关系种类。</summary>
    [ObservableProperty] private OomRelationKind _newOomRelKind = OomRelationKind.Association;

    // --- LDM / DDL / 代码生成 / 报表 / 差异 / 影响分析 ---
    /// <summary>获取或设置新建逻辑实体名称。</summary>
    [ObservableProperty] private string _newLogicalEntityName = string.Empty;
    /// <summary>获取或设置新建逻辑实体编码。</summary>
    [ObservableProperty] private string _newLogicalEntityCode = string.Empty;
    /// <summary>获取或设置实时生成的完整 DDL 脚本。</summary>
    [ObservableProperty] private string _ddlPreviewScript = string.Empty;
    /// <summary>获取或设置 OOM 代码生成目标语言。</summary>
    [ObservableProperty] private TargetCodeLanguage _selectedCodeLanguage = TargetCodeLanguage.CSharp;
    /// <summary>获取或设置实时生成的 OOM 源代码文本。</summary>
    [ObservableProperty] private string _generatedCodePreview = string.Empty;
    /// <summary>获取或设置报表导出格式。</summary>
    [ObservableProperty] private ReportFormat _selectedReportFormat = ReportFormat.Markdown;
    /// <summary>获取或设置模型设计说明书预览文本。</summary>
    [ObservableProperty] private string _reportPreviewText = string.Empty;
    /// <summary>获取或设置 SQL 逆向输入脚本。</summary>
    [ObservableProperty] private string _reverseSqlInput = string.Empty;
    /// <summary>获取或设置差异比较来源标题。</summary>
    [ObservableProperty] private string _diffSourceTitle = "尚未执行比较";
    /// <summary>获取或设置差异比较统计文本。</summary>
    [ObservableProperty] private string _diffStatsSummary = "可点击“SQL 往返验证”或导入 SQL/PDM 预览变更。";
    /// <summary>获取或设置影响分析当前焦点对象标题。</summary>
    [ObservableProperty] private string _impactTargetTitle = "点击任意对象查看上下游影响链";
    /// <summary>获取或设置底部工作区抽屉页签索引。</summary>
    [ObservableProperty] private int _selectedBottomTabIndex;
    /// <summary>获取或设置底部状态栏消息。</summary>
    [ObservableProperty] private string _statusMessage = "就绪";
    private (string Key, object?[] Arguments)? _statusFormat;

    /// <summary>保留状态栏消息的模板参数，切换语言时不解析或替换模型名。</summary>
    internal void SetStatus(string key, params object?[] arguments)
    {
        StatusMessage = Localization.UiText.Format(key, arguments);
        _statusFormat = (key, arguments);
    }

    partial void OnStatusMessageChanging(string value) => _statusFormat = null;

    /// <summary>已打开的页签在语言切换后也使用新语言显示最近一条状态。</summary>
    internal void RefreshLocalizedStatus()
    {
        OnPropertyChanged(nameof(CheckResultSummary));
        if (_statusFormat is { } message) SetStatus(message.Key, message.Arguments);
    }
    /// <summary>获取或设置脏状态指示文本。</summary>
    [ObservableProperty] private string _dirtyIndicatorText = "已同步";
    /// <summary>获取或设置诊断统计文本。</summary>
    /// <summary>诊断数量由视图按当前语言格式化。</summary>
    [ObservableProperty] private (int Errors, int Warnings, int Total) _diagnosticCounts;

    /// <summary>获取当前图纸是否为物理 ER 图（PDM）。</summary>
    public bool IsPdmDiagram => ActiveDiagramKind == DiagramKind.PhysicalEr;

    /// <summary>获取当前图纸是否为概念数据模型图（CDM）。</summary>
    public bool IsCdmDiagram => ActiveDiagramKind == DiagramKind.ConceptualEr;

    /// <summary>获取当前图纸是否为逻辑数据模型图（LDM）。</summary>
    public bool IsLdmDiagram => ActiveDiagramKind == DiagramKind.LogicalEr;

    /// <summary>获取当前图纸是否为业务流程图（BPM）。</summary>
    public bool IsBpmDiagram => ActiveDiagramKind == DiagramKind.BusinessProcess;

    /// <summary>获取当前图纸是否为面向对象 UML 类图（OOM）。</summary>
    public bool IsOomDiagram => ActiveDiagramKind == DiagramKind.UmlClass;

    /// <summary>获取当前图纸是否为项目依赖图（PRJ）。</summary>
    public bool IsPrjDiagram => ActiveDiagramKind == DiagramKind.ProjectDependency;

    /// <summary>获取当前是否未选中任何可编辑对象。</summary>
    public bool HasNoSelection => !HasSelectedTable && !HasSelectedCdmEntity && !HasSelectedBpmNode && !HasSelectedOomClassifier && !HasSelectedAnnotation;

    /// <summary>获取当前工具箱是否处于列表视图模式（用于视图切换按钮高亮）。</summary>
    public bool IsToolboxListMode => !IsToolboxGridMode;

    /// <summary>获取当前是否选中了两个及以上图元（可用于批量对齐/分布）。</summary>
    public bool HasMultiSelection => MultiSelectedCount >= 2;

    /// <summary>获取当前激活工具的中文操作提示条文本。</summary>
    public string ActiveToolBannerText => ActiveTool switch
    {
        CanvasToolMode.Pointer => "指针模式：单击选中 · 拖拽移动(智能吸附) · 拖拽8点缩放 · 空白处拉框多选 · 双击打开属性",
        CanvasToolMode.Grabber => "抓手模式：按住左键拖拽平移画布（右键或 Esc 返回指针）",
        CanvasToolMode.ConnectCdmInheritance => "继承工具：从子实体拖拽到父实体建立继承；或从新子实体拖到已有 ISA 枢纽追加多子类（右键/Esc 结束）",
        CanvasToolMode.ConnectLdmInheritance => "逻辑继承工具：从子逻辑实体拖拽到父实体或已有 ISA 枢纽（右键/Esc 结束）",
        CanvasToolMode.ZoomIn => "放大工具：点击画布放大视图（右键或 Esc 返回指针）",
        CanvasToolMode.ZoomOut => "缩小工具：点击画布缩小视图（右键或 Esc 返回指针）",
        CanvasToolMode.ZoomBox => "框选缩放：拖拽框选目标区域并自动缩放至适配窗口",
        CanvasToolMode.Properties => "属性探针：点击任意图元立即展开并聚焦属性检查器",
        CanvasToolMode.Delete => "剪刀删除模式：点击任意图元、批注或连线直接删除（右键或 Esc 退出）",
        _ when ActiveTool.ToString().StartsWith("Connect", StringComparison.Ordinal) => $"连线模式 ({ActiveTool})：在源图元按住鼠标并拖拽至目标图元释放即可创建关系（右键或 Esc 结束）",
        _ => $"放置模式 ({ActiveTool})：点击画布任意位置直接落放图元，支持连续放置（右键或 Esc 返回指针）"
    };

    /// <summary>获取是否可撤销。</summary>
    public bool CanUndo => _session.CanUndo;

    /// <summary>获取是否可重做。</summary>
    public bool CanRedo => _session.CanRedo;

    /// <summary>获取撤销提示。</summary>
    public string UndoTooltip => _session.UndoDescription is null ? "暂无可撤销操作" : $"撤销：{_session.UndoDescription}";

    /// <summary>获取重做提示。</summary>
    public string RedoTooltip => _session.RedoDescription is null ? "暂无可重做操作" : $"重做：{_session.RedoDescription}";

    /// <summary>获取是否存在待确认表删除。</summary>
    public bool HasPendingDeletion => PendingDeletionImpact is not null;

    /// <summary>获取缩放百分比文本。</summary>
    public string ZoomPercentText => $"{Math.Round(ZoomLevel * 100):0}%";

    /// <summary>获取底层活动文档（供自动化测试核验）。</summary>
    public ModelDocument CurrentDocument => _session.Document;

    partial void OnSearchTextChanged(string value)
    {
        ScheduleBrowserSearch();
    }
    partial void OnPendingDeletionImpactChanged(TableDeletionImpact? value) => OnPropertyChanged(nameof(HasPendingDeletion));
    partial void OnSelectedCodeLanguageChanged(TargetCodeLanguage value) => GeneratedCodePreview = _codeGenerator.Generate(_session.Document, value);
    partial void OnSelectedReportFormatChanged(ReportFormat value) => ReportPreviewText = _reportGenerator.Generate(_session.Document, value);
    partial void OnIsDarkModeChanged(bool value)
    {
        SyncThemeFromDarkModeFlag(value);
        _ = ApplyThemeSafeAsync(value);
    }

    partial void OnActiveDiagramKindChanged(DiagramKind value)
    {
        OnPropertyChanged(nameof(IsPdmDiagram));
        OnPropertyChanged(nameof(CanOpenDatabaseGeneration));
        OnPropertyChanged(nameof(IsCdmDiagram));
        OnPropertyChanged(nameof(HasDataItemOptions));
        OnPropertyChanged(nameof(IsLdmDiagram));
        OnPropertyChanged(nameof(IsBpmDiagram));
        OnPropertyChanged(nameof(IsOomDiagram));
        OnPropertyChanged(nameof(IsPrjDiagram));
        OnPropertyChanged(nameof(CanvasTitleBlockText));
        ActiveTool = CanvasToolMode.Pointer;
        RebuildToolbox();
    }

    partial void OnActiveToolChanged(CanvasToolMode value)
    {
        OnPropertyChanged(nameof(ActiveToolBannerText));
        OnPropertyChanged(nameof(IsNonPointerToolActive));
        SyncToolboxActiveHighlight();
    }

    partial void OnIsToolboxGridModeChanged(bool value)
    {
        OnPropertyChanged(nameof(IsToolboxListMode));
    }

    partial void OnMultiSelectedCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasMultiSelection));
    }

    partial void OnCurrentUserRoleChanged(string value)
    {
        if (_suppressSelectionSideEffects || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        _session.SetUserRole(value);
        StatusMessage = string.Equals(value, "Reviewer", StringComparison.OrdinalIgnoreCase)
            ? "已切换为只读评审者（Reviewer）：所有模型写入操作已受 RBAC 保护禁止修改。"
            : $"已切换当前仓库角色为 {value}。";
    }

    partial void OnSelectedBrowserTreeNodeChanged(BrowserTreeNodeViewModel? value)
    {
        if (_suppressSelectionSideEffects || value is null || string.IsNullOrWhiteSpace(value.ObjectId))
        {
            return;
        }

        if (HandleWorkspaceBrowserNodeSelection(value))
        {
            return;
        }

        switch (value.Category)
        {
            case "Diagram":
                SwitchToDiagram(value.ObjectId);
                break;
            case "Table":
                EnsureDiagramOfKind(DiagramKind.PhysicalEr);
                FocusTable(value.ObjectId);
                break;
            case "Column":
                if (value.ObjectId.Contains('|'))
                {
                    string[] parts = value.ObjectId.Split('|', 2);
                    EnsureDiagramOfKind(DiagramKind.PhysicalEr);
                    FocusTable(parts[0]);
                    SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => string.Equals(c.Id, parts[1], StringComparison.Ordinal));
                    IsInspectorVisible = true;
                }
                break;
            case "Key":
            case "Index":
                if (value.ObjectId.Split('|', 2) is [var tableId, var memberId])
                {
                    EnsureDiagramOfKind(DiagramKind.PhysicalEr);
                    FocusTable(tableId);
                    TableInspectorTab = 1;
                    SelectedInspectorKey = SelectedTableKeys.FirstOrDefault(k => k.Id == memberId);
                    SelectedInspectorIndex = SelectedTableIndexes.FirstOrDefault(i => i.Id == memberId);
                    IsInspectorVisible = true;
                }
                break;
            case "CdmEntity":
            case "LogicalEntity":
            case "BpmNode":
            case "BpmParticipant":
            case "OomClassifier":
            case "DatabaseView":
            case "ProjectDocument":
            case "DmmNode":
            case "XsmItem":
            case "EamNode":
                LocateBrowserSymbol(value.ObjectId);
                break;
            case "CdmAttribute":
            case "LogicalAttribute":
            case "LogicalIdentifier":
            case "OomAttribute":
            case "OomOperation":
                if (value.ObjectId.Split('|', 2) is [var ownerId, _]) LocateBrowserSymbol(ownerId);
                break;
            case "ForeignKey":
            case "ModelRelation":
                if (value.IsUndrawnRelationship)
                {
                    ClearInspectorSelection();
                    RefreshCanvasProjection();
                    StatusMessage = $"关系“{value.Title}”保存在模型中，尚未放到任何概念图。生成 PDM 时仍会参与转换。";
                    break;
                }
                SelectDiagnosticDiagram(value.ObjectId);
                SelectForeignKey(value.ObjectId);
                break;
            case "Requirement":
                SelectedBottomTabIndex = 5;
                IsBottomDrawerVisible = true;
                StatusMessage = $"已定位需求“{value.Title}”。";
                break;
        }
    }

    partial void OnSelectedDialectChanged(DatabaseDialectKind value)
    {
        if (_suppressSelectionSideEffects || _session.Document.TargetDialect == value)
        {
            return;
        }

        if (!TryBeginModelEdit("切换目标数据库"))
        {
            SelectedDialect = _session.Document.TargetDialect;
            return;
        }
        string nextVersion = _session.Document.TargetDialectVersions.GetValueOrDefault(value, DatabaseDialectDefaults.Version(value));
        try
        {
            _session.UpdateDocumentSettings(_session.Document.DisplayName, value, nextVersion);
        }
        catch (InvalidOperationException error)
        {
            SelectedDialect = _session.Document.TargetDialect;
            StatusMessage = error.Message;
            return;
        }
        StatusMessage = $"已切换目标方言为 {value} ({nextVersion})，DDL 预览已实时更新。";
    }

    partial void OnSelectedDiagramTabChanged(DiagramTabViewModel? value)
    {
        if (_suppressSelectionSideEffects || value is null || string.Equals(ActiveDiagramId, value.Id, StringComparison.Ordinal))
        {
            return;
        }

        SwitchToDiagram(value.Id);
    }

    partial void OnSelectedExplorerItemChanged(ExplorerItemViewModel? value)
    {
        if (_suppressSelectionSideEffects || value is null)
        {
            return;
        }

        switch (value.Category)
        {
            case "Diagram":
                SwitchToDiagram(value.ObjectId);
                break;
            case "Table":
                EnsureDiagramOfKind(DiagramKind.PhysicalEr);
                FocusTable(value.ObjectId);
                break;
            case "CdmEntity":
                EnsureDiagramOfKind(DiagramKind.ConceptualEr);
                FocusCdmEntity(value.ObjectId);
                break;
            case "BpmNode":
                EnsureDiagramOfKind(DiagramKind.BusinessProcess);
                FocusBpmNode(value.ObjectId);
                break;
            case "OomClassifier":
                EnsureDiagramOfKind(DiagramKind.UmlClass);
                FocusOomClassifier(value.ObjectId);
                break;
            case "ForeignKey":
                SelectForeignKey(value.ObjectId);
                StatusMessage = $"已选中外键“{value.Title}”。";
                break;
            case "LogicalEntity":
                EnsureDiagramOfKind(DiagramKind.LogicalEr);
                RefreshImpactAnalysis(value.ObjectId, value.Title);
                StatusMessage = $"已定位逻辑实体“{value.Title}”。";
                break;
            default:
                RefreshImpactAnalysis(value.ObjectId, value.Title);
                break;
        }
    }

    partial void OnSelectedColumnItemChanged(ColumnItemViewModel? value)
    {
        if (value is null)
        {
            return;
        }

        EditColumnDisplayName = value.DisplayName;
        EditColumnCode = value.Code;
        EditColumnType = value.LogicalType;
        EditColumnLength = value.Length?.ToString() ?? string.Empty;
        EditColumnPrecision = value.Precision?.ToString() ?? string.Empty;
        EditColumnScale = value.Scale?.ToString() ?? string.Empty;
        EditColumnNullable = value.IsNullable;
        EditColumnIdentity = value.IsIdentity;
        EditColumnDefaultValue = value.DefaultValue ?? string.Empty;
        EditColumnComment = value.Comment;
    }

    // ==================== 文档生命周期与全局命令 ====================

    /// <summary>新建空白多模型工程文档。</summary>
    [RelayCommand]
    private void NewBlankModel()
    {
        // 与新建向导一样保留原页签，防止空白模型沿用原模型的 XML 保存路径。
        OpenDocument(SampleModelFactory.CreateBlankDocument(SelectedDialect), null, null, [], isNew: true);
    }

    /// <summary>加载内置 7 图纸全模型企业综合演示工程。</summary>
    [RelayCommand]
    private void LoadEnterpriseSample()
    {
        var sample = SampleModelFactory.CreateEnterpriseSampleDocument();
        sample.Id = Guid.NewGuid().ToString("N");
        OpenDocument(sample, null, null, []);
    }

    /// <summary>跨平台打开源文件模型或 JSON 文件，保留当前文档。</summary>
    [RelayCommand]
    private Task OpenJsonModelAsync() => PickAndOpenModelAsync();

    /// <summary>保存当前模型并报告任何写入错误。</summary>
    [RelayCommand]
    private async Task SaveJsonModelAsync() => await TrySaveModelAsync(false);

    /// <summary>从捕获待保存版本到写入、取消或报错结束期间为真，禁止并行保存和提前关闭页签。</summary>
    internal bool IsSaveInProgress { get; private set; }

    /// <summary>保存所选模型，供单页签保存、全部保存和关闭确认共用。</summary>
    /// <param name="saveAs">为真时强制重新选择文件位置。</param>
    /// <returns>仅当写入或下载请求成功且当前版本与该次保存一致时为真。</returns>
    internal async Task<bool> TrySaveModelAsync(bool saveAs)
    {
        // 多个入口共用一把会话级锁，避免两个选择器或先后完成的写入相互覆盖保存位置。
        if (IsSaveInProgress || !Workspace.Documents.Contains(this)) return false;
        IsSaveInProgress = true;
        try
        {
            if (!saveAs && _saveInNativeFormat) return await TrySaveNativeModelAsync();
            ModelDocument snapshot = _session.Document;
            var markSaved = _session.CaptureSavePoint();
            string? destination = saveAs ? null : _session.FilePath;
            string? name = destination;
            if (destination != null && !OperatingSystem.IsBrowser())
            {
                _jsonContent = await _fileStorage.SaveCheckedAsync(destination, snapshot, _jsonContent);
            }
            else
            {
                string suggested = SanitizeFileName(snapshot.DisplayName) + ".mdl.json";
                var content = _serializer.SerializeToJson(snapshot);
                var saved = await _platformService.SaveTextFileAsync("保存模型为 Modelyx JSON", suggested, "json", content);
                if (saved is not { } result) return false;
                destination = result.LocalPath;
                _jsonContent = destination == null ? null : content;
                name = destination ?? result.FileName;
            }
            _sourceFile = name;
            if (saveAs) _saveInNativeFormat = false;
            markSaved(destination);
            SetStatus(HasUnsavedChanges ? "SavedEarlierVersion" : "ModelSaved", name);
            RememberPdmFiles();
            return !HasUnsavedChanges;
        }
        catch (Exception ex)
        {
            ShowFileError("保存模型", ex.Message);
            return false;
        }
        finally { IsSaveInProgress = false; }
    }

    /// <summary>撤销上一步操作。</summary>
    [RelayCommand]
    private void Undo()
    {
        if (!TryBeginModelEdit("撤销编辑")) return;
        if (_session.Undo())
        {
            PendingDeletionImpact = null;
            StatusMessage = "已撤销上一步操作。";
        }
    }

    /// <summary>重做操作。</summary>
    [RelayCommand]
    private void Redo()
    {
        if (!TryBeginModelEdit("重做编辑")) return;
        if (_session.Redo())
        {
            PendingDeletionImpact = null;
            StatusMessage = "已重做操作。";
        }
    }

    // ==================== 多模型图纸创建与视图控制 ====================

    /// <summary>新建 PDM 物理数据模型图纸。</summary>
    [RelayCommand]
    private void AddDiagram() => CreateAndSwitchDiagram(DiagramKind.PhysicalEr, "PDM · 物理图纸");

    /// <summary>新建 CDM 概念数据模型图纸。</summary>
    [RelayCommand]
    private void AddCdmDiagram() => CreateAndSwitchDiagram(DiagramKind.ConceptualEr, "CDM · 概念数据模型图");

    /// <summary>新建 LDM 逻辑数据模型图纸。</summary>
    [RelayCommand]
    private void AddLdmDiagram() => CreateAndSwitchDiagram(DiagramKind.LogicalEr, "LDM · 逻辑数据模型图");

    /// <summary>新建 BPM 业务流程图纸。</summary>
    [RelayCommand]
    private void AddBpmDiagram() => CreateAndSwitchDiagram(DiagramKind.BusinessProcess, "BPM · 业务流程图");

    /// <summary>创建 BPMN 编排图，可放置编排活动和参与方。</summary>
    [RelayCommand] private void AddChoreographyDiagram() => CreateAndSwitchDiagram(DiagramKind.BusinessProcess, "BPM · 编排图", "ChoreographyDiagram");

    /// <summary>创建 BPMN 会话图，可放置会话节点与参与方并连接。</summary>
    [RelayCommand] private void AddConversationDiagram() => CreateAndSwitchDiagram(DiagramKind.BusinessProcess, "BPM · 会话图", "ConversationDiagram");

    /// <summary>新建 OOM 面向对象 UML 类图纸。</summary>
    [RelayCommand]
    private void AddOomDiagram() => CreateAndSwitchDiagram(DiagramKind.UmlClass, "OOM · UML 类图");

    /// <summary>删除当前活动图纸视图。</summary>
    [RelayCommand]
    private void DeleteActiveDiagram()
    {
        if (!TryBeginModelEdit("删除图纸")) return;
        if (string.IsNullOrWhiteSpace(ActiveDiagramId) || _session.Document.Diagrams.Count <= 1)
        {
            StatusMessage = "文档至少需要保留一张图纸。";
            return;
        }

        _session.DeleteDiagram(ActiveDiagramId);
        StatusMessage = "已删除当前图纸视图（底层领域对象已保留）。";
    }

    /// <summary>对当前活动图纸执行自动整齐网格布局。</summary>
    [RelayCommand]
    private void AutoLayoutActiveDiagram()
    {
        if (!TryBeginModelEdit("自动布局")) return;
        if (!string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            _session.AutoLayoutDiagram(ActiveDiagramId);
            StatusMessage = "已对当前图纸执行自动布局。";
        }
    }

    /// <summary>放大画布。</summary>
    [RelayCommand] private void ZoomIn() => ZoomLevel *= DiagramViewport.ZoomStep;

    /// <summary>缩小画布。</summary>
    [RelayCommand] private void ZoomOut() => ZoomLevel /= DiagramViewport.ZoomStep;

    /// <summary>重置画布缩放为 100%。</summary>
    [RelayCommand] private void ResetZoom() => ZoomLevel = 1.0;

    /// <summary>响应画布点击任意表符号或通用图形符号，自动切换对应类型的上下文属性编辑器与影响分析。</summary>
    /// <param name="symbolId">选中的符号稳定标识。</param>
    [RelayCommand]
    private void SelectSymbol(string? symbolId)
    {
        if (string.IsNullOrWhiteSpace(symbolId) || string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        Diagram? diagram = _session.Document.FindDiagram(ActiveDiagramId);
        if (diagram is null)
        {
            return;
        }

        TableSymbol? tableSym = diagram.TableSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
        SelectedForeignKeyId = null;
        if (tableSym is not null)
        {
            SelectedSymbolId = tableSym.Id;
            FocusTable(tableSym.TableId);
            return;
        }

        DiagramNodeSymbol? nodeSym = diagram.NodeSymbols.FirstOrDefault(s => string.Equals(s.Id, symbolId, StringComparison.Ordinal));
        if (nodeSym is not null)
        {
            SelectedSymbolId = nodeSym.Id;
            switch (nodeSym.Kind)
            {
                case DiagramSymbolKind.ConceptualEntity:
                    FocusCdmEntity(nodeSym.ModelObjectId);
                    StatusMessage = "拖动属性行调整顺序，拖动标题移动实体。";
                    break;
                case DiagramSymbolKind.BpmStart:
                case DiagramSymbolKind.BpmEnd:
                case DiagramSymbolKind.BpmProcess:
                case DiagramSymbolKind.BpmSubProcess:
                case DiagramSymbolKind.BpmDecision:
                case DiagramSymbolKind.BpmSynchronization:
                case DiagramSymbolKind.BpmResource:
                case DiagramSymbolKind.BpmVariable:
                case DiagramSymbolKind.BpmBoundaryEvent:
                case DiagramSymbolKind.BpmMessageFormat:
                case DiagramSymbolKind.BpmChoreographyTask:
                case DiagramSymbolKind.BpmConversationNode:
                case DiagramSymbolKind.BpmProcessShortcut:
                case DiagramSymbolKind.BpmFileObject:
                case DiagramSymbolKind.BpmExtendedObject:
                    FocusBpmNode(nodeSym.ModelObjectId);
                    break;
                case DiagramSymbolKind.UmlClassifier:
                case DiagramSymbolKind.UmlActor:
                case DiagramSymbolKind.UmlUseCase:
                case DiagramSymbolKind.UmlLifeline:
                case DiagramSymbolKind.UmlState:
                case DiagramSymbolKind.UmlInitialState:
                case DiagramSymbolKind.UmlFinalState:
                    FocusOomClassifier(nodeSym.ModelObjectId);
                    break;
                default:
                    ClearInspectorSelection();
                    SelectedSymbolId = nodeSym.Id;
                    RefreshImpactAnalysis(nodeSym.ModelObjectId, $"{nodeSym.Kind} ({nodeSym.ModelObjectId})");
                    RefreshCanvasProjection();
                    break;
            }

            return;
        }

        DiagramAnnotation? annotation = diagram.Annotations.FirstOrDefault(a => string.Equals(a.Id, symbolId, StringComparison.Ordinal));
        if (annotation is not null)
        {
            FocusAnnotation(annotation.Id);
        }
    }

    /// <summary>响应画布选中连线事件。</summary>
    /// <param name="relationId">关系稳定标识。</param>
    [RelayCommand]
    private void SelectForeignKey(string? relationId)
    {
        // 关系的属性使用模型 ID，删除继承分支则需要保留实际命中的图符 ID。
        ClearInspectorSelection();
        var edge = CanvasGenericEdges.FirstOrDefault(item => item.SymbolId == relationId);
        var reference = CanvasEdges.FirstOrDefault(item => item.SymbolId == relationId);
        _selectedEdgeSymbolId = reference?.SymbolId ?? edge?.SymbolId;
        if (CanvasNoteLinks.Any(link => link.LinkId == relationId))
            _selectedNoteLinkId = relationId;
        else
            SelectedForeignKeyId = reference?.ForeignKeyId ?? edge?.ModelRelationId ?? relationId;
        RefreshCanvasProjection();
        if (string.IsNullOrWhiteSpace(relationId)) return;
        if (_selectedNoteLinkId is not null)
        {
            StatusMessage = "已选中批注连线。";
            return;
        }
        ForeignKey? fk = _session.Document.FindForeignKey(reference?.ForeignKeyId ?? relationId);
        StatusMessage = fk is not null
            ? $"已选中外键：{fk.ConstraintName}（ON DELETE {fk.DeleteAction}），拖动橙色端点可改接到其他表。"
            : CurrentDocument.ConceptualRelationships.Any(r => r.Id == SelectedForeignKeyId)
                ? "已选中概念关系，拖动橙色端点可改接到其他实体。"
                : $"已选中关系连线（{relationId}）。";
    }

    /// <summary>响应画布拖拽释放事件，提交单步可撤销的坐标移动命令。</summary>
    /// <param name="args">拖拽结果参数。</param>
    [RelayCommand]
    private void MoveSymbol(SymbolMovedEventArgs? args)
    {
        if (!TryBeginModelEdit("移动图元")) return;
        if (args is null || string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        _session.MoveTableSymbol(ActiveDiagramId, args.SymbolId, args.NewX, args.NewY);
        SetStatus("SymbolMoved", args.NewX, args.NewY);
    }

    // ==================== 工具箱、直接画布交互与面板折叠命令 ====================

    /// <summary>切换右侧 工具箱当前激活工具。</summary>
    /// <param name="toolMode">目标工具模式。</param>
    [RelayCommand]
    private void SelectTool(CanvasToolMode toolMode)
    {
        ActiveTool = toolMode;
        StatusMessage = ActiveToolBannerText;
    }

    /// <summary>将工具箱复位回标准指针选择模式（右键或 Esc 触发）。</summary>
    [RelayCommand]
    private void ResetToPointer()
    {
        ActiveTool = CanvasToolMode.Pointer;
    }

    /// <summary>切换右侧工具箱为经典紧凑图标网格模式。</summary>
    [RelayCommand]
    private void SetToolboxGridMode() => IsToolboxGridMode = true;

    /// <summary>切换右侧工具箱为图标+中文名称列表模式。</summary>
    [RelayCommand]
    private void SetToolboxListMode() => IsToolboxGridMode = false;

    /// <summary>展开或收起右侧 工具箱。</summary>
    [RelayCommand]
    private void ToggleToolbox() => IsToolboxVisible = !IsToolboxVisible;

    /// <summary>展开或收起左侧层级对象浏览器。</summary>
    [RelayCommand]
    private void ToggleBrowser() => IsBrowserVisible = !IsBrowserVisible;

    /// <summary>展开或收起最右侧上下文属性检查器。</summary>
    [RelayCommand]
    private void ToggleInspector() => IsInspectorVisible = !IsInspectorVisible;

    /// <summary>展开或收起底部工程输出与分析抽屉。</summary>
    [RelayCommand]
    private void ToggleBottomDrawer() => IsBottomDrawerVisible = !IsBottomDrawerVisible;

    /// <summary>响应画布在放置模式下点击精确世界坐标的请求，直接落放对应图元并保持连续放置模式。</summary>
    /// <param name="request">落放工具与逻辑坐标参数。</param>
    [RelayCommand]
    private void HandleCanvasPlace(CanvasPlaceRequest? request)
    {
        if (!TryBeginModelEdit("放置对象")) return;
        if (request is null || string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        string diagId = ActiveDiagramId;
        double x = request.X;
        double y = request.Y;
        string schema = DatabaseDialectDefaults.Schema(_session.Document.TargetDialect);

        switch (request.ToolMode)
        {
            case CanvasToolMode.PlaceTable:
                int tblSeq = _session.Document.Tables.Count + 1;
                string tblId = _session.AddTable($"新数据表_{tblSeq}", $"Table_{tblSeq}", schema, diagId, x, y);
                FocusTable(tblId);
                StatusMessage = $"已在 ({x:0}, {y:0}) 放置物理表 Table_{tblSeq}（继续点击可连续放置，右键/Esc 结束）。";
                break;

            case CanvasToolMode.PlaceAuditTable:
                string auditId = _session.AddPredefinedAuditTable(diagId, x, y);
                FocusTable(auditId);
                StatusMessage = $"已在 ({x:0}, {y:0}) 放置预定义标准审计表模板。";
                break;

            case CanvasToolMode.PlaceView:
                int viewSeq = _session.Document.Views.Count + 1;
                _session.AddDatabaseView(
                    new DatabaseView
                    {
                        Schema = schema,
                        DisplayName = $"视图_{viewSeq}",
                        Code = $"VW_View_{viewSeq}",
                        SqlQuery = "SELECT 1 AS SampleCol"
                    },
                    diagId,
                    x,
                    y);
                StatusMessage = $"已在 ({x:0}, {y:0}) 放置物理视图 VW_View_{viewSeq}。";
                break;

            case CanvasToolMode.PlaceProcedure:
                int spSeq = _session.Document.StoredProcedures.Count + 1;
                _session.AddStoredProcedure(new StoredProcedure
                {
                    Schema = schema,
                    Name = $"SP_Proc_{spSeq}",
                    ParametersSignature = "@Id BIGINT",
                    BodySql = "SELECT @Id;"
                });
                string spAnnId = _session.AddAnnotation(diagId, DiagramAnnotationKind.FileObject, x, y, $"SP_Proc_{spSeq}", "物理存储过程对象（已在 DDL 生成器注册）");
                FocusAnnotation(spAnnId);
                StatusMessage = $"已注册并放置存储过程 SP_Proc_{spSeq}。";
                break;

            case CanvasToolMode.PlacePackage:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.PackageBox, x, y));
                StatusMessage = "已放置模型包容器 (Package)。";
                break;

            case CanvasToolMode.PlaceArea:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.ArchitectureArea, x, y));
                StatusMessage = "已放置架构分区框 (Area)。";
                break;

            case CanvasToolMode.PlaceNote:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.Note, x, y));
                StatusMessage = "已放置黄色注释便签 (Note)，双击可编辑正文。";
                break;

            case CanvasToolMode.PlaceTitle:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.TitleBlock, x, y));
                StatusMessage = "已放置图纸标题块 (Title)。";
                break;

            case CanvasToolMode.PlaceText:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.FreeText, x, y));
                StatusMessage = "已放置自由文本标注 (Text)。";
                break;

            case CanvasToolMode.PlaceFileObject:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.FileObject, x, y));
                StatusMessage = "已放置外部文件附件符号 (File Object)。";
                break;

            case CanvasToolMode.PlaceRect:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.Rectangle, x, y));
                break;

            case CanvasToolMode.PlaceRoundedRect:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.RoundedRectangle, x, y));
                break;

            case CanvasToolMode.PlaceEllipse:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.Ellipse, x, y));
                break;

            case CanvasToolMode.PlaceLine:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.Line, x, y));
                break;

            case CanvasToolMode.PlaceArc:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.Arc, x, y));
                break;

            case CanvasToolMode.PlacePolyline:
                FocusAnnotation(_session.AddAnnotation(diagId, DiagramAnnotationKind.Polyline, x, y));
                break;

            case CanvasToolMode.PlaceCdmEntity:
                int cdmSeq = _session.Document.ConceptualEntities.Count + 1;
                string cdmId = _session.AddConceptualEntity($"概念实体_{cdmSeq}", $"Entity_{cdmSeq}", diagId, x, y);
                FocusCdmEntity(cdmId);
                StatusMessage = $"已在 ({x:0}, {y:0}) 放置概念实体 Entity_{cdmSeq}。";
                break;

            case CanvasToolMode.PlaceCdmInheritance:
                ConceptualEntity? parentEnt = _session.Document.ConceptualEntities.FirstOrDefault();
                ConceptualEntity? childEnt = _session.Document.ConceptualEntities.Skip(1).FirstOrDefault();
                if (parentEnt is not null && childEnt is not null)
                {
                    _session.ExecuteEdit("放置概念继承枢纽", doc =>
                    {
                        ConceptualInheritance inh = new()
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Name = "概念继承",
                            ParentEntityId = parentEnt.Id,
                            ChildEntityIds = [childEnt.Id]
                        };
                        doc.ConceptualInheritances.Add(inh);
                        Diagram? d = doc.FindDiagram(diagId);
                        if (d is not null)
                        {
                            string hubId = Guid.NewGuid().ToString("N");
                            d.NodeSymbols.Add(new DiagramNodeSymbol
                            {
                                Id = hubId,
                                ModelObjectId = inh.Id,
                                Kind = DiagramSymbolKind.InheritanceHub,
                                X = x,
                                Y = y,
                                Width = 76,
                                Height = 44,
                                AccentColor = "#FA8C16"
                            });
                            DiagramNodeSymbol? pSym = d.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, parentEnt.Id, StringComparison.Ordinal));
                            DiagramNodeSymbol? cSym = d.NodeSymbols.FirstOrDefault(n => string.Equals(n.ModelObjectId, childEnt.Id, StringComparison.Ordinal));
                            if (pSym is not null)
                            {
                                d.EdgeSymbols.Add(new DiagramEdgeSymbol { Id = Guid.NewGuid().ToString("N"), ModelRelationId = inh.Id, SourceNodeSymbolId = hubId, TargetNodeSymbolId = pSym.Id, StyleKind = "Inheritance", Label = "泛化" });
                            }

                            if (cSym is not null)
                            {
                                d.EdgeSymbols.Add(new DiagramEdgeSymbol { Id = Guid.NewGuid().ToString("N"), ModelRelationId = inh.Id, SourceNodeSymbolId = cSym.Id, TargetNodeSymbolId = hubId, StyleKind = "InheritanceLink" });
                            }
                        }
                    });
                    StatusMessage = $"已创建概念继承关系：{childEnt.DisplayName} 继承自 {parentEnt.DisplayName}。";
                }
                else
                {
                    StatusMessage = "请先在 CDM 图纸中放置至少 2 个概念实体。";
                }
                break;

            case CanvasToolMode.PlaceLdmEntity:
                int ldmSeq = _session.Document.LogicalEntities.Count + 1;
                _session.AddLogicalEntity($"逻辑实体_{ldmSeq}", $"LogicalEntity_{ldmSeq}", diagId, x, y);
                StatusMessage = $"已新增逻辑实体 LogicalEntity_{ldmSeq}。";
                break;

            case CanvasToolMode.PlaceBpmLane:
                int laneSeq = _session.Document.BpmLanes.Count + 1;
                _session.AddBpmLane($"业务组织泳道_{laneSeq}", "#1677FF");
                StatusMessage = $"已新增 BPM 组织泳道_{laneSeq}。";
                break;

            case CanvasToolMode.PlaceBpmStart:
                PlaceBpmNodeAt(BpmNodeKind.StartEvent, "开始", diagId, x, y);
                break;
            case CanvasToolMode.PlaceBpmProcess:
                PlaceBpmNodeAt(BpmNodeKind.Process, $"流程活动_{_session.Document.BpmNodes.Count + 1}", diagId, x, y);
                break;
            case CanvasToolMode.PlaceBpmSubProcess:
                PlaceBpmNodeAt(BpmNodeKind.SubProcess, $"复合子流程_{_session.Document.BpmNodes.Count + 1}", diagId, x, y);
                break;
            case CanvasToolMode.PlaceBpmDecision:
                PlaceBpmNodeAt(BpmNodeKind.Decision, "条件判断?", diagId, x, y);
                break;
            case CanvasToolMode.PlaceBpmSync:
                PlaceBpmNodeAt(BpmNodeKind.Synchronization, "并行同步", diagId, x, y);
                break;
            case CanvasToolMode.PlaceBpmResource:
                PlaceBpmNodeAt(BpmNodeKind.Resource, $"数据资源_{_session.Document.BpmNodes.Count + 1}", diagId, x, y);
                break;
            case CanvasToolMode.PlaceBpmEnd:
                PlaceBpmNodeAt(BpmNodeKind.EndEvent, "结束", diagId, x, y);
                break;
            case CanvasToolMode.PlaceBpmParticipant:
                if (_session.PlaceBpmParticipant(diagId, x, y) is { } participantId)
                {
                    var symbol = _session.Document.FindDiagram(diagId)!.NodeSymbols.First(s => s.ModelObjectId == participantId);
                    SelectSymbol(symbol.Id);
                    StatusMessage = "已放置参与者。";
                }
                break;
            case CanvasToolMode.PlaceBpmVariable:
            case CanvasToolMode.PlaceBpmFileObject:
            case CanvasToolMode.PlaceBpmExtendedObject:
            case CanvasToolMode.PlaceBpmMessageFormat:
            case CanvasToolMode.PlaceBpmConversation:
            case CanvasToolMode.PlaceBpmChoreography:
            case CanvasToolMode.PlaceBpmBoundaryEvent:
            case CanvasToolMode.PlaceBpmShortcut:
                BpmNodeKind notation = request.ToolMode switch
                {
                    CanvasToolMode.PlaceBpmVariable => BpmNodeKind.Variable,
                    CanvasToolMode.PlaceBpmFileObject => BpmNodeKind.FileObject,
                    CanvasToolMode.PlaceBpmExtendedObject => BpmNodeKind.ExtendedObject,
                    CanvasToolMode.PlaceBpmMessageFormat => BpmNodeKind.MessageFormat,
                    CanvasToolMode.PlaceBpmConversation => BpmNodeKind.ConversationNode,
                    CanvasToolMode.PlaceBpmChoreography => BpmNodeKind.ChoreographyTask,
                    CanvasToolMode.PlaceBpmBoundaryEvent => BpmNodeKind.BoundaryEvent,
                    _ => BpmNodeKind.ProcessShortcut
                };
                var target = _session.Document.FindDiagram(diagId)?.NodeSymbols.FirstOrDefault(s => s.Id == SelectedSymbolId);
                if (_session.PlaceBpmNotationNode(diagId, notation, x, y, target?.ModelObjectId) is { } notationId)
                {
                    FocusBpmNode(notationId);
                    StatusMessage = $"已放置{_session.Document.FindBpmNode(notationId)!.Name}。";
                }
                else StatusMessage = notation switch
                {
                    BpmNodeKind.BoundaryEvent => "请点击一个已有活动，边界事件会附着到它的边缘。",
                    BpmNodeKind.ProcessShortcut => "请先用指针选中目标流程活动，再放置其快捷方式。",
                    _ => "请在业务流程模型图纸中放置对象。"
                };
                break;

            case CanvasToolMode.PlaceOomClass:
                PlaceOomAt(OomClassifierKind.Class, "DomainClass", diagId, x, y);
                break;
            case CanvasToolMode.PlaceOomInterface:
                PlaceOomAt(OomClassifierKind.Interface, "IService", diagId, x, y);
                break;
            case CanvasToolMode.PlaceOomAbstract:
                PlaceOomAt(OomClassifierKind.AbstractClass, "AbstractBase", diagId, x, y);
                break;
            case CanvasToolMode.PlaceOomEnum:
                PlaceOomAt(OomClassifierKind.Enum, "StatusEnum", diagId, x, y);
                break;

            case CanvasToolMode.PlaceUmlActor:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlActor, $"参与者_{_session.Document.OomClassifiers.Count + 1}", x, y);
                break;
            case CanvasToolMode.PlaceUmlUseCase:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlUseCase, $"业务用例_{_session.Document.OomClassifiers.Count + 1}", x, y);
                break;
            case CanvasToolMode.PlaceUmlLifeline:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlLifeline, $":Service_{_session.Document.OomClassifiers.Count + 1}", x, y);
                break;
            case CanvasToolMode.PlaceUmlInitial:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlInitialState, "Initial", x, y);
                break;
            case CanvasToolMode.PlaceUmlState:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlState, $"状态_{_session.Document.OomClassifiers.Count + 1}", x, y);
                break;
            case CanvasToolMode.PlaceUmlFinal:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlFinalState, "Final", x, y);
                break;

            case CanvasToolMode.PlaceXsmElement:
                int xeSeq = _session.Document.XsmItems.Count + 1;
                _session.AddXsmItem($"Element_{xeSeq}", XsmNodeKind.Element, "xs:string", null, diagId, x, y);
                StatusMessage = $"已放置 XSM 元素 Element_{xeSeq}，W3C XSD 预览已实时更新。";
                break;
            case CanvasToolMode.PlaceXsmComplexType:
                int xcSeq = _session.Document.XsmItems.Count + 1;
                _session.AddXsmItem($"ComplexType_{xcSeq}", XsmNodeKind.ComplexType, "xs:complexType", null, diagId, x, y);
                StatusMessage = $"已放置 XSM 复合类型 ComplexType_{xcSeq}。";
                break;

            case CanvasToolMode.PlaceEamNode:
                int eamSeq = _session.Document.EamNodes.Count + 1;
                _session.AddEamNode($"架构组件_{eamSeq}", $"EAM_{eamSeq}", NewEamLayer, NewEamLayer.ToString(), diagId, x, y);
                StatusMessage = $"已放置 {NewEamLayer} 层架构组件 EAM_{eamSeq}。";
                break;

            case CanvasToolMode.PlaceUmlActivity:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlActivityAction, $"活动动作_{_session.Document.OomClassifiers.Count + 1}", x, y);
                break;
            case CanvasToolMode.PlaceUmlComponent:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlComponent, $"Component_{_session.Document.OomClassifiers.Count + 1}", x, y);
                break;
            case CanvasToolMode.PlaceUmlNode:
                _session.AddUmlExtendedNode(diagId, DiagramSymbolKind.UmlNode, $"ServerNode_{_session.Document.OomClassifiers.Count + 1}", x, y);
                break;

            case CanvasToolMode.PlaceDmmSource:
                _session.AddDmmNode($"数据源_{_session.Document.DmmNodes.Count + 1}", "Source", "抽取源表数据", diagId, x, y);
                break;
            case CanvasToolMode.PlaceDmmTransform:
                _session.AddDmmNode($"转换清洗_{_session.Document.DmmNodes.Count + 1}", "Transform", "过滤与字段映射", diagId, x, y);
                break;
            case CanvasToolMode.PlaceDmmTarget:
                _session.AddDmmNode($"目标数仓_{_session.Document.DmmNodes.Count + 1}", "Target", "加载至目标表", diagId, x, y);
                break;
        }
    }

    /// <summary>响应画布拖拽连线释放事件，在源图元与目标图元间建立真实的领域关系与连线。</summary>
    /// <param name="request">拖拽连线参数。</param>
    [RelayCommand]
    private void HandleCanvasConnect(CanvasConnectRequest? request)
    {
        if (!TryBeginModelEdit("连接对象")) return;
        if (request is null || string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        string edgeKind = request.ToolMode switch
        {
            CanvasToolMode.ConnectReference => "PdmReference",
            CanvasToolMode.ConnectNoteLink => "NoteLink",
            CanvasToolMode.ConnectCdmRel => "CdmRelationship",
            CanvasToolMode.ConnectCdmM2N => "CdmManyToMany",
            CanvasToolMode.ConnectCdmInheritance => "CdmInheritance",
            CanvasToolMode.ConnectLdmRel => "LdmRelationship",
            CanvasToolMode.ConnectLdmInheritance => "LdmInheritance",
            CanvasToolMode.ConnectBpmFlow => "BpmFlow",
            CanvasToolMode.ConnectBpmResourceFlow => "BpmResourceFlow",
            CanvasToolMode.ConnectBpmMessageFlow => "BpmMessageFlow",
            CanvasToolMode.ConnectBpmConversation => "BpmConversationLink",
            CanvasToolMode.ConnectBpmExtendedDependency => "BpmExtendedDependency",
            CanvasToolMode.ConnectOomInheritance => "UmlInheritance",
            CanvasToolMode.ConnectOomRealization => "UmlRealization",
            CanvasToolMode.ConnectOomComposition => "UmlComposition",
            CanvasToolMode.ConnectOomAggregation => "UmlAggregation",
            CanvasToolMode.ConnectOomAssociation when ActiveDiagramKind == DiagramKind.UmlUseCase => "UmlUseCaseAssociation",
            CanvasToolMode.ConnectOomAssociation => "UmlAssociation",
            CanvasToolMode.ConnectOomDependency => "UmlDependency",
            CanvasToolMode.ConnectUmlInclude => "UmlInclude",
            CanvasToolMode.ConnectUmlExtend => "UmlExtend",
            _ => "UmlAssociation"
        };

        string? createdId = _session.CreateEdgeByDrag(ActiveDiagramId, request.SourceSymbolId, request.TargetSymbolId, edgeKind);
        if (createdId is not null)
        {
            var drawn = CanvasGenericEdges.LastOrDefault(edge => edge.ModelRelationId == createdId && edge.SourceSymbolId == request.SourceSymbolId);
            SelectForeignKey(drawn?.SymbolId ?? createdId);
        }
        StatusMessage = createdId is not null
            ? $"已通过画布拖拽成功建立 {edgeKind} 关系连线（可单步撤销）。"
            : edgeKind switch
            {
                "BpmConversationLink" => "请连接一名参与者和一个会话节点，每对对象只需一条会话连接。",
                "BpmMessageFlow" => "请从发送参与者或活动拖到另一个接收参与者或活动。",
                _ => "连线未建立：请确认拖拽的起点与终点属于匹配的图元类型。"
            };
    }

    /// <summary>响应画布八点控点缩放释放事件，提交尺寸变更命令。</summary>
    /// <param name="request">缩放结果参数。</param>
    [RelayCommand]
    private void HandleCanvasResize(CanvasResizeRequest? request)
    {
        if (!TryBeginModelEdit("缩放图元")) return;
        if (request is null || string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        _session.ResizeSymbol(ActiveDiagramId, request.SymbolId, request.X, request.Y, request.Width, request.Height);
        StatusMessage = $"已调整图元尺寸为 {request.Width:0}×{request.Height:0}。";
    }

    /// <summary>响应画布多图元或自由批注拖拽释放事件，提交单条可撤销的批量移动命令。</summary>
    /// <param name="request">多图元新坐标集合。</param>
    [RelayCommand]
    private void HandleCanvasMultiMove(CanvasMultiMoveRequest? request)
    {
        if (!TryBeginModelEdit("移动图元")) return;
        if (request is null || request.Positions.Count == 0 || string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        _session.MoveMultipleSymbols(ActiveDiagramId, request.Positions);
        StatusMessage = $"已移动 {request.Positions.Count} 个图元（可单步撤销）。";
    }

    /// <summary>响应剪刀删除工具或 Delete 键请求，移除图纸上的图元、批注或连线。</summary>
    /// <param name="targetId">待移除目标稳定标识。</param>
    [RelayCommand]
    private void HandleCanvasDelete(string? targetId)
    {
        if (!TryBeginModelEdit("删除图元")) return;
        if (string.IsNullOrWhiteSpace(targetId) || string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        string diagramId = ActiveDiagramId;
        WithNoteChoice("删除图元或关系", targetId, shared =>
        {
            bool selected = SelectedSymbolId == targetId || SelectedAnnotationId == targetId || SelectedForeignKeyId == targetId
                || _selectedNoteLinkId == targetId || _selectedEdgeSymbolId == targetId
                || CanvasGenericEdges.Any(edge => edge.IsSelected && edge.SymbolId == targetId);
            bool deletedKey = CurrentDocument.FindForeignKey(targetId) != null || CanvasEdges.Any(e => e.SymbolId == targetId);
            _session.DeleteSymbolOrElementByTool(diagramId, targetId, shared);
            if (selected)
            {
                ClearInspectorSelection();
                RefreshCanvasProjection();
            }

            StatusMessage = deletedKey ? "已删除外键关系（可按 Ctrl+Z 撤销）。" : "已删除所选图元或连线（可按 Ctrl+Z 撤销）。";
        });
    }

    /// <summary>双击物理表或使用属性探针时打开表属性，其他图元沿用其专属检查器。</summary>
    /// <param name="symbolId">图元或批注标识。</param>
    [RelayCommand]
    private void HandleCanvasDoubleClick(string? symbolId)
    {
        if (!string.IsNullOrWhiteSpace(symbolId))
        {
            if (CanvasNoteLinks.Any(link => link.LinkId == symbolId)) return;
            string modelId = CanvasEdges.FirstOrDefault(edge => edge.SymbolId == symbolId)?.ForeignKeyId
                ?? CanvasGenericEdges.FirstOrDefault(edge => edge.SymbolId == symbolId)?.ModelRelationId ?? symbolId;
            if (CanOpenObjectProperties && ExtendedObjectPropertiesViewModel.HasModelRelation(CurrentDocument, modelId))
            {
                SelectForeignKey(symbolId);
                OpenModelProperties("ModelRelation", modelId);
                return;
            }
            SelectSymbol(symbolId);
            if (CanvasNodes.FirstOrDefault(node => node.SymbolId == symbolId) is { } tableNode)
            {
                OpenTableProperties(tableNode.TableId);
                return;
            }
            var diagram = ActiveDiagramId is null ? null : CurrentDocument.FindDiagram(ActiveDiagramId);
            var symbol = diagram?.NodeSymbols.FirstOrDefault(n => n.Id == symbolId);
            if (symbol?.Kind == DiagramSymbolKind.ProjectDocument)
            {
                OpenProjectMemberCommand.Execute(new BrowserTreeNodeViewModel("ProjectDocument", symbol.ModelObjectId, ""));
                return;
            }
            if (symbol?.Kind == DiagramSymbolKind.EamNode && CurrentDocument.FindDiagram(symbol.ModelObjectId) is { } linkedDiagram)
            {
                SwitchToDiagram(linkedDiagram.Id);
                return;
            }
            if (symbol != null && PropertyCategory(symbol.Kind) is { } category && OpenModelProperties(category, symbol.ModelObjectId)) return;
            if (diagram?.Annotations.Any(a => a.Id == symbolId) == true) IsInspectorVisible = true;
        }
    }

    /// <summary>同步画布当前多选图元集合（用于驱动顶部对齐与等距分布工具栏）。</summary>
    /// <param name="symbolIds">多选符号标识列表。</param>
    [RelayCommand]
    private void UpdateMultiSelection(IReadOnlyList<string>? symbolIds)
    {
        _multiSelectedSymbolIds = symbolIds ?? [];
        MultiSelectedCount = _multiSelectedSymbolIds.Count;
    }

    /// <summary>对当前框选的多个图元执行对齐或等距分布排版。</summary>
    /// <param name="alignmentMode">对齐模式（Left/Right/Top/Bottom/CenterX/CenterY/DistributeH/DistributeV）。</param>
    [RelayCommand]
    private void AlignSelectedSymbols(string? alignmentMode)
    {
        if (!TryBeginModelEdit("对齐图元")) return;
        if (string.IsNullOrWhiteSpace(ActiveDiagramId) || string.IsNullOrWhiteSpace(alignmentMode) || _multiSelectedSymbolIds.Count < 2)
        {
            StatusMessage = "请先在画布按住左键框选或 Ctrl+点击 2 个及以上图元后再执行对齐。";
            return;
        }

        _session.AlignSymbols(ActiveDiagramId, _multiSelectedSymbolIds, alignmentMode);
        StatusMessage = $"已对 {_multiSelectedSymbolIds.Count} 个图元执行 {alignmentMode} 对齐排版。";
    }

    /// <summary>保存右侧属性面板对当前选中自由符号或批注的修改。</summary>
    [RelayCommand]
    private void SaveSelectedAnnotation()
    {
        if (!TryBeginModelEdit("保存批注")) return;
        if (string.IsNullOrWhiteSpace(ActiveDiagramId) || string.IsNullOrWhiteSpace(SelectedAnnotationId))
        {
            return;
        }

        _session.UpdateAnnotation(ActiveDiagramId, SelectedAnnotationId, EditAnnotationTitle.Trim(), EditAnnotationText, EditAnnotationFillColor, EditAnnotationStrokeColor);
        StatusMessage = $"已更新批注/自由符号“{EditAnnotationTitle.Trim()}”。";
    }

    /// <summary>删除当前选中的自由符号或批注。</summary>
    [RelayCommand]
    private void DeleteSelectedAnnotation()
    {
        if (!TryBeginModelEdit("删除批注")) return;
        if (string.IsNullOrWhiteSpace(ActiveDiagramId) || string.IsNullOrWhiteSpace(SelectedAnnotationId))
        {
            return;
        }

        _session.DeleteAnnotation(ActiveDiagramId, SelectedAnnotationId);
        ClearInspectorSelection();
        StatusMessage = "已删除选中的自由符号/批注（可撤销）。";
    }

    // ==================== 扩展图纸新建 + .pdm/.xsd 导出 + RQM + DBMS 配置 + 仓库版本管理 ====================

    /// <summary>新建 UML 用例图图纸。</summary>
    [RelayCommand] private void AddUseCaseDiagram() => CreateAndSwitchDiagram(DiagramKind.UmlUseCase, "UML · 用例图");

    /// <summary>新建 UML 时序图图纸。</summary>
    [RelayCommand] private void AddSequenceDiagram() => CreateAndSwitchDiagram(DiagramKind.UmlSequence, "UML · 时序图");

    /// <summary>新建 UML 状态机图图纸。</summary>
    [RelayCommand] private void AddStatechartDiagram() => CreateAndSwitchDiagram(DiagramKind.UmlStatechart, "UML · 状态图");

    /// <summary>新建 XSM XML Schema 模式图图纸。</summary>
    [RelayCommand] private void AddXmlSchemaDiagram() => CreateAndSwitchDiagram(DiagramKind.XmlSchema, "XSM · XML模式图");

    /// <summary>新建 EAM 企业架构蓝图图纸。</summary>
    [RelayCommand] private void AddEamDiagram() => CreateAndSwitchDiagram(DiagramKind.EnterpriseArchitecture, "EAM · 企业架构图");

    /// <summary>将当前物理模型反向导出为 标准 `.pdm` XML 文件。</summary>
    [RelayCommand]
    private async Task ExportPdmXmlAsync()
    {
        string xml = _session.Document.Kind == ModelKind.Physical && _nativeBaseline?.Kind == ModelKind.Physical
            ? BuildNativeExport(_session.Document).Xml : _pdmExporter.ExportToPdmXml(_session.Document);
        string suggested = $"{SanitizeFileName(_session.Document.DisplayName)}.pdm";
        (string FileName, string? LocalPath)? saved = await ExportTextFileAsync("导出物理模型 (.pdm)", suggested, "pdm", xml);
        if (IsFileMessageOpen) return;
        StatusMessage = saved is null ? "已取消导出 .pdm 文件。" : $"已导出 .pdm 文件：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>将当前模型导出为标准 W3C XML Schema（`.xsd`）文件。</summary>
    [RelayCommand]
    private async Task ExportXsdSchemaAsync()
    {
        string xsd = _xsdGenerator.GenerateXsd(_session.Document);
        XsdPreviewText = xsd;
        string suggested = $"{SanitizeFileName(_session.Document.DisplayName)}.xsd";
        (string FileName, string? LocalPath)? saved = await ExportTextFileAsync("导出 W3C XML Schema (.xsd)", suggested, "xsd", xsd);
        if (IsFileMessageOpen) return;
        StatusMessage = saved is null ? "已取消导出 .xsd 文件。" : $"已导出标准 W3C XSD 文件：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>复制生成的 W3C XSD 规范到系统剪贴板。</summary>
    [RelayCommand]
    private async Task CopyXsdSchemaAsync()
    {
        await _platformService.CopyToClipboardAsync(XsdPreviewText);
        StatusMessage = "已复制 W3C XSD 内容到剪贴板。";
    }

    /// <summary>新增一条需求管理矩阵（RQM）需求条目并自动绑定当前选中模型对象。</summary>
    [RelayCommand]
    private void AddRequirement()
    {
        if (!TryBeginModelEdit("新建需求")) return;
        if (string.IsNullOrWhiteSpace(NewRequirementTitle))
        {
            StatusMessage = "请先输入需求标题。";
            return;
        }

        string? linkedId = SelectedTableId ?? SelectedCdmEntityId ?? SelectedBpmNodeId ?? SelectedOomClassifierId;
        string code = string.IsNullOrWhiteSpace(NewRequirementCode) ? $"REQ-{_session.Document.Requirements.Count + 1:D3}" : NewRequirementCode.Trim();
        _session.AddRequirement(code, NewRequirementTitle, NewRequirementDescription, NewRequirementPriority, "已评审", NewRequirementOwner, linkedId);
        NewRequirementCode = string.Empty;
        NewRequirementTitle = string.Empty;
        NewRequirementDescription = string.Empty;
        StatusMessage = $"已新增可追溯需求 {code}。";
    }

    /// <summary>删除指定 RQM 需求条目。</summary>
    /// <param name="requirementId">需求稳定标识。</param>
    [RelayCommand]
    private void DeleteRequirement(string? requirementId)
    {
        if (!TryBeginModelEdit("删除需求")) return;
        if (!string.IsNullOrWhiteSpace(requirementId))
        {
            _session.DeleteRequirement(requirementId);
            StatusMessage = "已删除需求条目（可撤销）。";
        }
    }

    /// <summary>保存当前编辑的 DBMS 方言配置（对应 .xdb 命名模板与类型映射规则）。</summary>
    [RelayCommand]
    private void SaveCurrentDbmsProfile()
    {
        if (!TryBeginModelEdit("保存数据库配置")) return;
        DbmsProfile existing = _session.Document.DbmsProfiles.FirstOrDefault(p => p.Dialect == SelectedDialect)?.Clone()
            ?? new DbmsProfile { Dialect = SelectedDialect };
        existing.Name = string.IsNullOrWhiteSpace(EditDbmsProfileName) ? $"{SelectedDialect} 标准规范 (.xdb)" : EditDbmsProfileName.Trim();
        existing.PrimaryKeyNameTemplate = string.IsNullOrWhiteSpace(EditDbmsPkTemplate) ? "PK_{Table}" : EditDbmsPkTemplate.Trim();
        existing.ForeignKeyNameTemplate = string.IsNullOrWhiteSpace(EditDbmsFkTemplate) ? "FK_{Child}_{Parent}" : EditDbmsFkTemplate.Trim();
        existing.TypeMappings = [];

        foreach (string rawLine in (EditDbmsTypeMappingsText ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = rawLine.Split('=', 2);
            if (parts.Length == 2
                && Enum.TryParse<LogicalDataType>(parts[0].Trim(), ignoreCase: true, out LogicalDataType parsedType)
                && !string.IsNullOrWhiteSpace(parts[1]))
            {
                existing.TypeMappings.Add(new DbmsTypeMappingRule
                {
                    LogicalType = parsedType,
                    PhysicalTypeTemplate = parts[1].Trim()
                });
            }
        }

        _session.SaveDbmsProfile(existing);
        StatusMessage = $"已保存 DBMS 配置“{existing.Name}”（共 {existing.TypeMappings.Count} 条类型映射）。";
    }

    /// <summary>将当前模型状态签入本地仓库（Repository）形成可对比、可回滚的版本快照。</summary>
    [RelayCommand]
    private void CheckInRevision()
    {
        if (!TryBeginModelEdit("签入版本")) return;
        ModelRevisionSnapshot snapshot = _versionService.CreateRevisionSnapshot(
            _session.Document,
            NewRevisionLabel,
            NewRevisionAuthor,
            NewRevisionMessage);
        _session.AddRevisionSnapshot(snapshot);
        NewRevisionLabel = string.Empty;
        NewRevisionMessage = string.Empty;
        StatusMessage = $"已签入仓库版本 {snapshot.VersionLabel}（{snapshot.CommitMessage}）。";
    }

    /// <summary>将指定历史签入版本与当前活动模型执行结构差异比对。</summary>
    /// <param name="revisionId">历史版本标识。</param>
    [RelayCommand]
    private void CompareWithRevision(string? revisionId)
    {
        ModelRevisionSnapshot? rev = _session.Document.Revisions.FirstOrDefault(r => string.Equals(r.RevisionId, revisionId, StringComparison.Ordinal));
        if (rev is null)
        {
            return;
        }

        ModelDiffResult diff = _versionService.CompareWithRevision(_session.Document, rev);
        LoadDiffPreview(diff);
        SelectedBottomTabIndex = 2;
        IsBottomDrawerVisible = true;
        StatusMessage = $"已完成当前模型与历史版本 {rev.VersionLabel} 的差异比对，共检出 {diff.Items.Count} 项变更。";
    }

    /// <summary>将当前模型一键回滚还原至指定历史签入版本（本次回滚本身支持 Ctrl+Z 撤销）。</summary>
    /// <param name="revisionId">历史版本标识。</param>
    [RelayCommand]
    private void RestoreRevision(string? revisionId)
    {
        if (!TryBeginModelEdit("恢复版本")) return;
        ModelRevisionSnapshot? rev = _session.Document.Revisions.FirstOrDefault(r => string.Equals(r.RevisionId, revisionId, StringComparison.Ordinal));
        if (rev is null)
        {
            return;
        }

        ModelDocument? restored = _versionService.RestoreRevision(_session.Document, rev);
        if (restored is null)
        {
            StatusMessage = $"版本 {rev.VersionLabel} 快照损坏，无法还原。";
            return;
        }

        _session.ApplyImportedDocument(restored, $"回滚至仓库版本 {rev.VersionLabel}");
        ActiveDiagramId = CurrentDocument.ResolveDefaultDiagram()?.Id;
        RefreshAllProjections();
        StatusMessage = $"已回滚至历史版本 {rev.VersionLabel}（支持按 Ctrl+Z 撤销本次回滚）。";
    }

    // ==================== 全功能补齐命令：拐点、导航、显示偏好、SVG、多格式导出、增量迁移、三方合并、GLM、XEM、GTL、DMM ====================

    /// <summary>响应画布拖拽外键连线转折点，提交可撤销的路径更新命令。</summary>
    /// <param name="request">转折点坐标请求。</param>
    [RelayCommand]
    private void HandleEdgeBendPoints(CanvasBendPointRequest? request)
    {
        if (request is null || string.IsNullOrWhiteSpace(ActiveDiagramId)) return;
        _session.UpdateForeignKeyBendPoints(ActiveDiagramId, request.FkSymbolId, request.BendPoints);
        StatusMessage = $"已更新外键连线路径（{request.BendPoints.Count} 个自定义转折点）。";
    }

    /// <summary>触发画布全图自适应视图（F8）。</summary>
    [RelayCommand] private void FitAllCanvas() => ViewportActionToken = $"FitAll:{++_viewportTokenCounter}";

    /// <summary>触发画布恢复 100% 实际尺寸（F5）。</summary>
    [RelayCommand] private void ActualSizeCanvas() => ViewportActionToken = $"ActualSize:{++_viewportTokenCounter}";

    /// <summary>触发画布视图历史后退（F9）。</summary>
    [RelayCommand] private void NavigateViewBack() => ViewportActionToken = $"Back:{++_viewportTokenCounter}";

    /// <summary>触发画布视图历史前进（Shift+F9）。</summary>
    [RelayCommand] private void NavigateViewForward() => ViewportActionToken = $"Forward:{++_viewportTokenCounter}";

    /// <summary>切换当前图纸的打印分页虚线网格显示（F10）。</summary>
    [RelayCommand]
    private void TogglePageBreaks()
    {
        if (string.IsNullOrWhiteSpace(ActiveDiagramId)) return;
        DiagramDisplayPreferences next = CanvasDisplayPreferences.Clone();
        next.ShowPageBreaks = !next.ShowPageBreaks;
        _session.UpdateDiagramDisplayPreferences(ActiveDiagramId, next);
        StatusMessage = next.ShowPageBreaks ? "已开启分页虚线网格显示。" : "已隐藏分页虚线网格。";
    }

    /// <summary>切换画布右下角缩略图导航鹰眼（Overview Minimap）。</summary>
    [RelayCommand]
    private void ToggleMinimap()
    {
        if (string.IsNullOrWhiteSpace(ActiveDiagramId)) return;
        DiagramDisplayPreferences next = CanvasDisplayPreferences.Clone();
        next.ShowMinimap = !next.ShowMinimap;
        _session.UpdateDiagramDisplayPreferences(ActiveDiagramId, next);
        StatusMessage = next.ShowMinimap ? "已显示右下角鹰眼缩略图。" : "已隐藏鹰眼缩略图。";
    }

    /// <summary>切换表/实体卡片的 Name / Code 显示模式（Display Preferences）。</summary>
    [RelayCommand]
    private void ToggleDisplayCodeMode()
    {
        if (string.IsNullOrWhiteSpace(ActiveDiagramId)) return;
        DiagramDisplayPreferences next = CanvasDisplayPreferences.Clone();
        next.DisplayCodeInsteadOfName = !next.DisplayCodeInsteadOfName;
        _session.UpdateDiagramDisplayPreferences(ActiveDiagramId, next);
        StatusMessage = next.DisplayCodeInsteadOfName ? "已切换为物理 Code 显示模式。" : "已切换为业务中文显示名模式。";
    }

    /// <summary>切换表卡片是否显示列数据类型。</summary>
    [RelayCommand]
    private void ToggleShowDataTypes()
    {
        if (string.IsNullOrWhiteSpace(ActiveDiagramId)) return;
        DiagramDisplayPreferences next = CanvasDisplayPreferences.Clone();
        next.ShowDataTypes = !next.ShowDataTypes;
        _session.UpdateDiagramDisplayPreferences(ActiveDiagramId, next);
        StatusMessage = next.ShowDataTypes ? "已显示列数据类型。" : "已隐藏列数据类型（紧凑模式）。";
    }

    /// <summary>将当前活动图纸的页面设置批量应用到文档内全部图纸（Batch Page Setup）。</summary>
    [RelayCommand]
    private void BatchApplyPageSetup()
    {
        Diagram? active = string.IsNullOrWhiteSpace(ActiveDiagramId) ? null : _session.Document.FindDiagram(ActiveDiagramId);
        DiagramPageSetup setup = active?.PageSetup ?? DiagramPageSetup.Default;
        _session.ApplyPageSetupToAllDiagrams(setup);
        StatusMessage = $"已将当前页面设置批量应用至全部 {_session.Document.Diagrams.Count} 张图纸（可单步撤销）。";
    }

    /// <summary>在画布快速内联重命名当前选中符号或批注。</summary>
    [RelayCommand]
    private void CommitInlineRename()
    {
        if (string.IsNullOrWhiteSpace(ActiveDiagramId) || string.IsNullOrWhiteSpace(SelectedSymbolId) || string.IsNullOrWhiteSpace(InlineRenameText))
        {
            return;
        }

        _session.RenameSymbolInline(ActiveDiagramId, SelectedSymbolId, InlineRenameText);
        StatusMessage = $"已内联重命名为“{InlineRenameText.Trim()}”。";
    }

    /// <summary>新建 UML 活动图。</summary>
    [RelayCommand] private void AddActivityDiagram() => CreateAndSwitchDiagram(DiagramKind.UmlActivity, "UML · 活动图");

    /// <summary>新建 UML 组件图。</summary>
    [RelayCommand] private void AddComponentDiagram() => CreateAndSwitchDiagram(DiagramKind.UmlComponent, "UML · 组件图");

    /// <summary>新建 UML 部署图。</summary>
    [RelayCommand] private void AddDeploymentDiagram() => CreateAndSwitchDiagram(DiagramKind.UmlDeployment, "UML · 部署图");

    /// <summary>新建 DMM 数据移动与 ETL 血缘图。</summary>
    [RelayCommand] private void AddDmmDiagram() => CreateAndSwitchDiagram(DiagramKind.DataMovement, "DMM · ETL数据移动图");

    /// <summary>新建 FEM 自由建模图。</summary>
    [RelayCommand] private void AddFreeModelDiagram() => CreateAndSwitchDiagram(DiagramKind.FreeModel, "FEM · 自由建模图");

    /// <summary>将当前活动图纸导出为独立无损矢量 `.svg` 图像文件。</summary>
    [RelayCommand]
    private async Task ExportDiagramSvgAsync()
    {
        if (string.IsNullOrWhiteSpace(ActiveDiagramId)) return;
        string svg = _svgExporter.ExportDiagramToSvg(_session.Document, ActiveDiagramId);
        Diagram? diag = _session.Document.FindDiagram(ActiveDiagramId);
        string suggested = $"{SanitizeFileName(diag?.Name ?? "diagram")}.svg";
        (string FileName, string? LocalPath)? saved = await _platformService.SaveTextFileAsync("导出矢量 SVG 图纸", suggested, "svg", svg);
        StatusMessage = saved is null ? "已取消导出 SVG。" : $"已导出无损矢量 SVG 图纸：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>导出 标准 `.cdm` XML 文件。</summary>
    [RelayCommand]
    private async Task ExportCdmXmlAsync()
    {
        string xml = _session.Document.Kind == ModelKind.Conceptual && _nativeBaseline?.Kind == ModelKind.Conceptual
            ? BuildNativeExport(_session.Document).Xml : _multiFormatExporter.ExportCdmXml(_session.Document);
        (string FileName, string? LocalPath)? saved = await _platformService.SaveTextFileAsync("导出概念模型 (.cdm)", $"{SanitizeFileName(_session.Document.DisplayName)}.cdm", "cdm", xml);
        StatusMessage = saved is null ? "已取消导出 .cdm。" : $"已导出 .cdm：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>导出逻辑数据模型 `.ldm` XML 文件。</summary>
    [RelayCommand]
    private async Task ExportLdmXmlAsync()
    {
        string xml = _multiFormatExporter.ExportLdmXml(_session.Document);
        (string FileName, string? LocalPath)? saved = await _platformService.SaveTextFileAsync("导出逻辑模型 (.ldm)", $"{SanitizeFileName(_session.Document.DisplayName)}.ldm", "ldm", xml);
        StatusMessage = saved is null ? "已取消导出 .ldm。" : $"已导出 .ldm：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>导出业务流程模型 `.bpm` XML 文件。</summary>
    [RelayCommand]
    private async Task ExportBpmXmlAsync()
    {
        string xml = _multiFormatExporter.ExportBpmXml(_session.Document);
        (string FileName, string? LocalPath)? saved = await _platformService.SaveTextFileAsync("导出业务流程模型 (.bpm)", $"{SanitizeFileName(_session.Document.DisplayName)}.bpm", "bpm", xml);
        StatusMessage = saved is null ? "已取消导出 .bpm。" : $"已导出 .bpm：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>导出面向对象模型 `.oom` XML 文件。</summary>
    [RelayCommand]
    private async Task ExportOomXmlAsync()
    {
        string xml = _multiFormatExporter.ExportOomXml(_session.Document);
        (string FileName, string? LocalPath)? saved = await _platformService.SaveTextFileAsync("导出面向对象模型 (.oom)", $"{SanitizeFileName(_session.Document.DisplayName)}.oom", "oom", xml);
        StatusMessage = saved is null ? "已取消导出 .oom。" : $"已导出 .oom：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>导出项目依赖 `.prj` XML 文件。</summary>
    [RelayCommand]
    private async Task ExportPrjXmlAsync()
    {
        string xml = _session.Document.Kind == ModelKind.Project && _nativeBaseline?.Kind == ModelKind.Project
            ? BuildNativeExport(_session.Document).Xml : _multiFormatExporter.ExportPrjXml(_session.Document);
        (string FileName, string? LocalPath)? saved = await _platformService.SaveTextFileAsync("导出项目模型 (.prj)", $"{SanitizeFileName(_session.Document.DisplayName)}.prj", "prj", xml);
        StatusMessage = saved is null ? "已取消导出 .prj。" : $"已导出 .prj：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>复制增量 ALTER TABLE 迁移脚本到系统剪贴板。</summary>
    [RelayCommand]
    private async Task CopyMigrationDdlAsync()
    {
        await _platformService.CopyToClipboardAsync(MigrationDdlPreview);
        StatusMessage = "已复制增量 ALTER TABLE 迁移脚本到剪贴板。";
    }

    /// <summary>将增量 ALTER TABLE 迁移脚本保存为 `.sql` 文件。</summary>
    [RelayCommand]
    private async Task ExportMigrationDdlAsync()
    {
        (string FileName, string? LocalPath)? saved = await _platformService.SaveTextFileAsync("导出增量迁移 SQL 脚本", $"{SanitizeFileName(_session.Document.DisplayName)}_migration.sql", "sql", MigrationDdlPreview);
        StatusMessage = saved is null ? "已取消导出迁移脚本。" : $"已导出迁移 SQL：{saved.Value.LocalPath ?? saved.Value.FileName}";
    }

    /// <summary>执行物理模型到逻辑模型与概念模型的双向反向同步（PDM → LDM → CDM）。</summary>
    [RelayCommand]
    private void ReverseSyncPdmToLdmCdm()
    {
        string summary = _session.ReverseSyncPhysicalToLogicalAndConceptual(_reverseSyncService);
        StatusMessage = summary;
    }

    /// <summary>对最早基线版本、当前活动分支与指定目标历史版本执行三方合并（3-Way Merge）。</summary>
    /// <param name="targetRevisionId">要并入的历史或分支版本标识。</param>
    [RelayCommand]
    private void RunThreeWayBranchMerge(string? targetRevisionId)
    {
        List<ModelRevisionSnapshot> revs = _session.Document.Revisions;
        if (revs.Count < 2)
        {
            ThreeWayMergeSummary = "请先至少签入 2 个版本（共同祖先 Base + 分支版本 Theirs）后再执行三方合并。";
            StatusMessage = ThreeWayMergeSummary;
            return;
        }

        ModelRevisionSnapshot baseRev = revs[^1];
        ModelRevisionSnapshot theirsRev = string.IsNullOrWhiteSpace(targetRevisionId)
            ? revs[0]
            : revs.FirstOrDefault(r => string.Equals(r.RevisionId, targetRevisionId, StringComparison.Ordinal)) ?? revs[0];

        DocumentLoadResult baseLoaded = _serializer.DeserializeFromJson(baseRev.SnapshotJson);
        DocumentLoadResult theirsLoaded = _serializer.DeserializeFromJson(theirsRev.SnapshotJson);
        if (baseLoaded.Document is null || theirsLoaded.Document is null)
        {
            ThreeWayMergeSummary = "基线或目标版本快照解析失败。";
            return;
        }

        ThreeWayMergeResult mergeResult = _threeWayMergeService.Merge(baseLoaded.Document, _session.Document, theirsLoaded.Document);
        ModelDocument merged = mergeResult.MergedDocument;
        merged.Revisions = _session.Document.Revisions.Select(r => r.Clone()).ToList();

        _session.ApplyImportedDocument(merged, $"三方合并 (Base={baseRev.VersionLabel}, Theirs={theirsRev.VersionLabel})");
        ThreeWayMergeSummary = mergeResult.HasConflicts
            ? $"三方合并完成：自动合并 {mergeResult.AutoMergedCount} 项，检出 {mergeResult.Conflicts.Count} 项并发冲突（默认保留本分支 Ours）：{string.Join("；", mergeResult.Conflicts.Select(c => c.ObjectTitle))}"
            : $"三方合并无冲突完成：成功自动并入 {mergeResult.AutoMergedCount} 项变更（可单步撤销）。";
        StatusMessage = ThreeWayMergeSummary;
    }

    /// <summary>切换或新建模型仓库分支。</summary>
    [RelayCommand]
    private void SwitchOrCreateBranch()
    {
        if (string.IsNullOrWhiteSpace(NewBranchName)) return;
        _session.UpdateRepositoryWorkspaceState(NewBranchName.Trim(), _session.Document.CheckedOutBy);
        StatusMessage = $"已切换当前模型仓库分支为：{NewBranchName.Trim()}。";
    }

    /// <summary>切换模型仓库签出排他编辑锁（Check-Out / Release Lock）。</summary>
    [RelayCommand]
    private void ToggleCheckOutLock()
    {
        string? nextOwner = string.IsNullOrWhiteSpace(_session.Document.CheckedOutBy) ? NewRevisionAuthor : null;
        _session.UpdateRepositoryWorkspaceState(_session.Document.ActiveBranch, nextOwner);
        StatusMessage = nextOwner is null ? "已释放仓库签出锁定。" : $"已由 {nextOwner} 签出锁定当前模型。";
    }

    /// <summary>新增物理数据库序列（Sequence）。</summary>
    [RelayCommand]
    private void AddSequence()
    {
        string name = string.IsNullOrWhiteSpace(NewSequenceName) ? $"SEQ_Auto_{_session.Document.Sequences.Count + 1}" : NewSequenceName.Trim();
        _session.AddSequence(new DatabaseSequence { Schema = _session.Document.Schemas.FirstOrDefault() ?? "dbo", Name = name, StartWith = 1, IncrementBy = 1 });
        NewSequenceName = string.Empty;
        StatusMessage = $"已新增物理序列 {name}，DDL 已实时更新。";
    }

    /// <summary>删除指定物理数据库序列。</summary>
    /// <param name="sequenceId">序列标识。</param>
    [RelayCommand]
    private void DeleteSequence(string? sequenceId)
    {
        if (!string.IsNullOrWhiteSpace(sequenceId))
        {
            _session.DeleteSequence(sequenceId);
            StatusMessage = "已删除数据库序列。";
        }
    }

    /// <summary>为当前选中表添加 CHECK 检查约束并保存包路径与表空间。</summary>
    [RelayCommand]
    private void AddCheckConstraintToSelectedTable()
    {
        if (string.IsNullOrWhiteSpace(SelectedTableId)) return;
        _session.UpdateTablePhysicalOptions(SelectedTableId, EditTablePackageName, EditTableTablespace);
        if (!string.IsNullOrWhiteSpace(NewCheckConstraintExpr))
        {
            string ckName = string.IsNullOrWhiteSpace(NewCheckConstraintName) ? $"CK_{EditTableCode}_{DateTime.UtcNow.Ticks % 1000}" : NewCheckConstraintName.Trim();
            _session.AddCheckConstraint(SelectedTableId, new CheckConstraint { Name = ckName, Expression = NewCheckConstraintExpr.Trim() });
            NewCheckConstraintName = string.Empty;
            NewCheckConstraintExpr = string.Empty;
            StatusMessage = $"已保存表包路径/表空间并新增检查约束 {ckName}。";
        }
        else
        {
            StatusMessage = "已保存表的包路径（Package）与表空间配置。";
        }
    }

    /// <summary>向企业业务词汇表（GLM）添加标准术语。</summary>
    [RelayCommand]
    private void AddGlossaryTerm()
    {
        if (string.IsNullOrWhiteSpace(NewGlossaryName) || string.IsNullOrWhiteSpace(NewGlossaryCode))
        {
            StatusMessage = "请输入中文术语名与对应的标准英文编码。";
            return;
        }

        _session.AddGlossaryTerm(new GlossaryTerm
        {
            Name = NewGlossaryName.Trim(),
            StandardCode = NewGlossaryCode.Trim(),
            Category = string.IsNullOrWhiteSpace(NewGlossaryCategory) ? "业务" : NewGlossaryCategory.Trim()
        });
        NewGlossaryName = string.Empty;
        NewGlossaryCode = string.Empty;
        StatusMessage = "已新增 GLM 词汇表标准术语。";
    }

    /// <summary>删除指定 GLM 业务术语。</summary>
    /// <param name="termId">术语标识。</param>
    [RelayCommand]
    private void DeleteGlossaryTerm(string? termId)
    {
        if (!string.IsNullOrWhiteSpace(termId))
        {
            _session.DeleteGlossaryTerm(termId);
            StatusMessage = "已删除 GLM 术语。";
        }
    }

    /// <summary>依据 GLM 业务词汇表一键标准化全模型物理表/列的英文标识 Code。</summary>
    [RelayCommand]
    private void ApplyGlossaryStandardization()
    {
        int count = _session.ApplyGlossaryStandardization();
        StatusMessage = $"已完成 GLM 词汇表命名标准化，共规范更新 {count} 个表/列标识符（可单步撤销）。";
    }

    /// <summary>新增 `.xem` 元模型扩展属性定义。</summary>
    [RelayCommand]
    private void AddMetamodelExtension()
    {
        if (string.IsNullOrWhiteSpace(NewExtName))
        {
            StatusMessage = "请输入元模型扩展名称。";
            return;
        }

        _session.AddMetamodelExtension(new MetamodelExtension
        {
            Name = NewExtName.Trim(),
            TargetMetaclass = string.IsNullOrWhiteSpace(NewExtMetaclass) ? "Table" : NewExtMetaclass.Trim(),
            Stereotype = NewExtStereotype.Trim(),
            AttributeName = NewExtAttrName.Trim(),
            DefaultValue = "Default"
        });
        NewExtName = string.Empty;
        StatusMessage = "已注册自定义 .xem 元模型扩展。";
    }

    /// <summary>实时执行 GTL 自定义代码/文档生成模板。</summary>
    [RelayCommand]
    private void RunGtlTemplate()
    {
        GtlTemplateOutput = _templateEngine.Evaluate(_session.Document, EditGtlTemplateBody);
        StatusMessage = $"GTL 模板求值完成（输出 {GtlTemplateOutput.Length} 字符）。";
    }

    /// <summary>保存当前编辑的 GTL 自定义模板到模型文档并立即执行求值预览。</summary>
    [RelayCommand]
    private void SaveGtlTemplate()
    {
        CustomTemplateDef existing = _session.Document.CustomTemplates.FirstOrDefault() ?? new CustomTemplateDef();
        existing.Name = string.IsNullOrWhiteSpace(EditGtlTemplateName) ? "自定义 GTL 模板" : EditGtlTemplateName.Trim();
        existing.TemplateBody = EditGtlTemplateBody;
        _session.SaveCustomTemplate(existing);
        RunGtlTemplate();
    }

    // ==================== PDM 物理建模命令（表 / 视图 / 触发器 / 存储过程 / 列 / 键 / 索引 / 外键） ====================

    /// <summary>在当前物理图纸新建表。</summary>
    [RelayCommand]
    private void AddTable()
    {
        if (!TryBeginModelEdit("新建表")) return;
        EnsureDiagramOfKind(DiagramKind.PhysicalEr);
        int nextSeq = _session.Document.Tables.Count + 1;
        string schema = DatabaseDialectDefaults.Schema(_session.Document.TargetDialect);
        string tableId = _session.AddTable($"新数据表_{nextSeq}", $"Table_{nextSeq}", schema, ActiveDiagramId, 72 + ((nextSeq - 1) % 3) * 290, 72 + ((nextSeq - 1) / 3) * 210);
        FocusTable(tableId);
        StatusMessage = $"已新建物理表 Table_{nextSeq}。";
    }

    /// <summary>新建 PDM 数据库视图并放置卡片到物理图纸。</summary>
    [RelayCommand]
    private void AddDatabaseView()
    {
        if (!TryBeginModelEdit("新建视图")) return;
        EnsureDiagramOfKind(DiagramKind.PhysicalEr);
        int seq = _session.Document.Views.Count + 1;
        Table? firstTable = _session.Document.Tables.FirstOrDefault();
        DatabaseView view = new()
        {
            Schema = firstTable?.Schema ?? "dbo",
            DisplayName = $"业务查询视图_{seq}",
            Code = $"VW_Summary_{seq}",
            SqlQuery = firstTable is null
                ? "SELECT 1 AS Id"
                : $"SELECT * FROM {firstTable.GetQualifiedCode()}",
            Comment = "新增物理数据库视图"
        };
        _session.AddDatabaseView(view, ActiveDiagramId, 80 + (seq - 1) * 280, 320);
        StatusMessage = $"已新建物理视图 {view.Code} 并同步更新 DDL 预览。";
    }

    /// <summary>为当前选中物理表新建审计触发器。</summary>
    [RelayCommand]
    private void AddDatabaseTrigger()
    {
        if (!TryBeginModelEdit("新建触发器")) return;
        Table? target = string.IsNullOrWhiteSpace(SelectedTableId)
            ? _session.Document.Tables.FirstOrDefault()
            : _session.Document.FindTable(SelectedTableId);
        if (target is null)
        {
            StatusMessage = "请先创建或选中一张物理表再添加触发器。";
            return;
        }

        int seq = _session.Document.Triggers.Count + 1;
        _session.AddDatabaseTrigger(new DatabaseTrigger
        {
            TableId = target.Id,
            Name = $"TR_{target.Code}_Audit_{seq}",
            Timing = "AFTER",
            Event = "INSERT, UPDATE",
            BodySql = $"-- 针对表 {target.Code} 的变更审计逻辑"
        });
        StatusMessage = $"已为表 {target.Code} 新建触发器 TR_{target.Code}_Audit_{seq}。";
    }

    /// <summary>新建物理存储过程并自动加入 DDL 计划。</summary>
    [RelayCommand]
    private void AddStoredProcedure()
    {
        if (!TryBeginModelEdit("新建存储过程")) return;
        int seq = _session.Document.StoredProcedures.Count + 1;
        _session.AddStoredProcedure(new StoredProcedure
        {
            Schema = _session.Document.Schemas.FirstOrDefault() ?? string.Empty,
            Name = $"SP_BusinessProcess_{seq}",
            ParametersSignature = "@TargetId BIGINT",
            BodySql = "SELECT @TargetId AS ProcessedId;"
        });
        StatusMessage = $"已新建存储过程 SP_BusinessProcess_{seq}。";
    }

    /// <summary>保存物理表元数据。</summary>
    [RelayCommand]
    private void SaveTableMetadata()
    {
        if (string.IsNullOrWhiteSpace(SelectedTableId))
        {
            return;
        }

        // 侧栏与双击属性页共用提交逻辑，校验失败时将草稿显示在同一个可修正的窗口。
        if (_session.Document.FindTable(SelectedTableId) is not { } table) return;
        var draft = CreateTableDraft(table);
        draft.LinkNameAndCode = false;
        draft.Name = EditTableDisplayName;
        draft.Code = EditTableCode;
        draft.Owner = EditTableSchema;
        draft.Comment = EditTableComment;
        draft.AcceptCommand.Execute(null);
        if (draft.HasError) TableProperties = draft;
        else StatusMessage = $"已更新表“{draft.Code}”属性。";
    }

    /// <summary>分析删除当前表的受影响外键与符号清单。</summary>
    [RelayCommand]
    private void RequestDeleteSelectedTable()
    {
        if (string.IsNullOrWhiteSpace(SelectedTableId))
        {
            return;
        }

        TableDeletionImpact impact = _session.AnalyzeTableDeletion(SelectedTableId);
        PendingDeletionImpact = impact;
        string fkText = impact.AffectedForeignKeys.Count == 0 ? "无受影响外键" : $"将级联移除 {impact.AffectedForeignKeys.Count} 个外键：{string.Join("、", impact.AffectedForeignKeys)}";
        string symText = impact.AffectedSymbols.Count == 0 ? "无受影响图纸符号" : $"将移除：{string.Join("；", impact.AffectedSymbols)}";
        PendingDeletionSummary = $"确认删除表 {impact.TableLabel}？{fkText}；{symText}。";
    }

    /// <summary>确认执行表级联删除。</summary>
    [RelayCommand]
    private void ConfirmDeleteSelectedTable()
    {
        if (!TryBeginModelEdit("删除表")) return;
        if (PendingDeletionImpact is null)
        {
            return;
        }

        string tableId = PendingDeletionImpact.TableId;
        PendingDeletionImpact = null;
        PendingDeletionSummary = string.Empty;
        WithNoteChoice("删除表及关联引用", tableId, shared =>
        {
            _session.DeleteTable(tableId, shared);
            SelectFirstAvailableTable();
            StatusMessage = "已删除表及其关联引用与符号（可单步撤销）。";
        });
    }

    /// <summary>取消待确认表删除。</summary>
    [RelayCommand]
    private void CancelDeleteSelectedTable()
    {
        PendingDeletionImpact = null;
        PendingDeletionSummary = string.Empty;
    }

    /// <summary>将选中物理表放入当前图纸。</summary>
    [RelayCommand]
    private void PlaceSelectedTableOnActiveDiagram()
    {
        if (!TryBeginModelEdit("放置表符号")) return;
        if (string.IsNullOrWhiteSpace(SelectedTableId) || string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        Diagram? diagram = _session.Document.FindDiagram(ActiveDiagramId);
        int count = diagram?.TableSymbols.Count ?? 0;
        SelectedSymbolId = _session.PlaceTableOnDiagram(ActiveDiagramId, SelectedTableId, 80 + (count % 3) * 290, 80 + (count / 3) * 210);
        RefreshCanvasProjection();
        StatusMessage = "已在当前图纸放置表符号引用。";
    }

    /// <summary>仅从当前图纸移出选中符号（不删模型对象）。</summary>
    [RelayCommand]
    private void RemoveSelectedSymbolFromDiagram()
    {
        if (!TryBeginModelEdit("移除图符")) return;
        if (string.IsNullOrWhiteSpace(ActiveDiagramId) || string.IsNullOrWhiteSpace(SelectedSymbolId))
        {
            return;
        }

        string diagramId = ActiveDiagramId, symbolId = SelectedSymbolId;
        WithNoteChoice("从本图移除符号", symbolId, shared =>
        {
            _session.RemoveSymbolFromDiagram(diagramId, symbolId, shared);
            SelectedSymbolId = null;
            RefreshCanvasProjection();
            StatusMessage = "已仅从当前图纸移除该符号，底层模型对象保持完整。";
        }, onlyHere: true);
    }

    /// <summary>向选中物理表添加新列。</summary>
    [RelayCommand]
    private void AddColumnToSelectedTable()
    {
        if (!TryBeginModelEdit("新增列")) return;
        if (string.IsNullOrWhiteSpace(SelectedTableId))
        {
            return;
        }

        Table? table = _session.Document.FindTable(SelectedTableId);
        if (table is null)
        {
            return;
        }

        int nextIdx = table.Columns.Count + 1;
        Column newCol = new() { Id = Guid.NewGuid().ToString("N"), DisplayName = $"业务列_{nextIdx}", Code = $"Column_{nextIdx}", LogicalType = LogicalDataType.NVarChar, Length = 64, IsNullable = true };
        _session.AddColumn(SelectedTableId, newCol);
        SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => string.Equals(c.Id, newCol.Id, StringComparison.Ordinal));
    }

    /// <summary>保存列属性修改。</summary>
    [RelayCommand]
    private void SaveSelectedColumn()
    {
        if (!TryBeginModelEdit("保存列属性")) return;
        if (string.IsNullOrWhiteSpace(SelectedTableId) || SelectedColumnItem is null)
        {
            return;
        }

        Table? table = _session.Document.FindTable(SelectedTableId);
        if (table?.FindColumn(SelectedColumnItem.Id) is not { } original) return;
        string name = EditColumnDisplayName?.Trim() ?? "", code = EditColumnCode?.Trim() ?? "";
        if (name.Length == 0 || code.Length == 0
            || table.Columns.Any(c => c.Id != original.Id && (string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase)
                || string.Equals(c.DisplayName, name, StringComparison.OrdinalIgnoreCase))))
        {
            ShowFileError("保存列属性", "列名称和代码不能为空，且在同一张表中必须唯一。");
            return;
        }
        if (new[] { EditColumnLength, EditColumnPrecision, EditColumnScale }.Any(s => !string.IsNullOrWhiteSpace(s) && !int.TryParse(s, out _)))
        {
            ShowFileError("保存列属性", "长度、精度和小数位数需要填写整数，未指定的值可以留空。");
            return;
        }
        // 从原列复制，修改名称或注释时应保留 PDM 带入的原生类型、数据域、自增设置和稳定来源标识。
        var updated = original.Clone();
        updated.DisplayName = name;
        updated.Code = code;
        updated.LogicalType = EditColumnType;
        updated.Length = ParseNullableInt(EditColumnLength);
        updated.Precision = ParseNullableInt(EditColumnPrecision);
        updated.Scale = ParseNullableInt(EditColumnScale);
        if (updated.LogicalType != original.LogicalType || updated.Length != original.Length
            || updated.Precision != original.Precision || updated.Scale != original.Scale) updated.DialectTypeOverride = null;
        updated.IsNullable = EditColumnNullable;
        updated.IsIdentity = EditColumnIdentity;
        updated.DefaultValue = string.IsNullOrWhiteSpace(EditColumnDefaultValue) ? null : EditColumnDefaultValue.Trim();
        updated.Comment = EditColumnComment?.Trim() ?? "";
        _session.UpdateColumn(SelectedTableId, updated);
        SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => string.Equals(c.Id, updated.Id, StringComparison.Ordinal));
    }

    /// <summary>删除选中列。</summary>
    [RelayCommand]
    private void DeleteSelectedColumn()
    {
        if (!TryBeginModelEdit("删除列")) return;
        if (!string.IsNullOrWhiteSpace(SelectedTableId) && SelectedColumnItem is not null)
        {
            _session.DeleteColumn(SelectedTableId, SelectedColumnItem.Id);
            SelectedColumnItem = SelectedTableColumns.FirstOrDefault();
        }
    }

    /// <summary>上移选中列。</summary>
    [RelayCommand]
    private void MoveSelectedColumnUp()
    {
        if (!TryBeginModelEdit("移动列")) return;
        if (!string.IsNullOrWhiteSpace(SelectedTableId) && SelectedColumnItem is not null)
        {
            string id = SelectedColumnItem.Id;
            _session.MoveColumn(SelectedTableId, id, -1);
            SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
        }
    }

    /// <summary>下移选中列。</summary>
    [RelayCommand]
    private void MoveSelectedColumnDown()
    {
        if (!TryBeginModelEdit("移动列")) return;
        if (!string.IsNullOrWhiteSpace(SelectedTableId) && SelectedColumnItem is not null)
        {
            string id = SelectedColumnItem.Id;
            _session.MoveColumn(SelectedTableId, id, 1);
            SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
        }
    }

    /// <summary>切换选中列的主键归属。</summary>
    [RelayCommand]
    private void ToggleSelectedColumnPrimaryKey()
    {
        if (!TryBeginModelEdit("编辑主键")) return;
        if (!string.IsNullOrWhiteSpace(SelectedTableId) && SelectedColumnItem is not null)
        {
            string id = SelectedColumnItem.Id;
            _session.TogglePrimaryKeyColumn(SelectedTableId, id);
            SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
        }
    }

    /// <summary>基于选中列创建唯一键约束。</summary>
    [RelayCommand]
    private void AddUniqueKeyForSelectedColumn()
    {
        if (!TryBeginModelEdit("创建唯一键")) return;
        if (string.IsNullOrWhiteSpace(SelectedTableId) || SelectedColumnItem is null)
        {
            return;
        }

        Table? table = _session.Document.FindTable(SelectedTableId);
        if (table is not null)
        {
            _session.AddOrUpdateKey(SelectedTableId, new TableKey { Name = $"UQ_{table.Code}_{SelectedColumnItem.Code}", IsPrimary = false, ColumnIds = [SelectedColumnItem.Id] });
        }
    }

    /// <summary>删除指定键约束。</summary>
    /// <param name="keyId">键标识。</param>
    [RelayCommand]
    private void DeleteKey(string? keyId)
    {
        if (!TryBeginModelEdit("删除键")) return;
        if (!string.IsNullOrWhiteSpace(SelectedTableId) && !string.IsNullOrWhiteSpace(keyId))
        {
            _session.DeleteKey(SelectedTableId, keyId);
        }
    }

    /// <summary>基于选中列创建物理索引。</summary>
    [RelayCommand]
    private void AddIndexForSelectedColumn()
    {
        if (!TryBeginModelEdit("创建索引")) return;
        if (string.IsNullOrWhiteSpace(SelectedTableId) || SelectedColumnItem is null)
        {
            return;
        }

        Table? table = _session.Document.FindTable(SelectedTableId);
        if (table is not null)
        {
            _session.AddOrUpdateIndex(SelectedTableId, new TableIndex
            {
                Name = $"{(NewIndexIsUnique ? "UX" : "IX")}_{table.Code}_{SelectedColumnItem.Code}",
                IsUnique = NewIndexIsUnique,
                Columns = [new IndexColumn { ColumnId = SelectedColumnItem.Id, Direction = NewIndexSortDirection }]
            });
        }
    }

    /// <summary>删除指定物理索引。</summary>
    /// <param name="indexId">索引标识。</param>
    [RelayCommand]
    private void DeleteIndex(string? indexId)
    {
        if (!TryBeginModelEdit("删除索引")) return;
        if (!string.IsNullOrWhiteSpace(SelectedTableId) && !string.IsNullOrWhiteSpace(indexId))
        {
            _session.DeleteIndex(SelectedTableId, indexId);
        }
    }

    /// <summary>以当前选中表作为子表向选定父表建立外键约束（支持复合外键与循环外键）。</summary>
    [RelayCommand]
    private void CreateForeignKeyToParentTable()
    {
        if (!TryBeginModelEdit("创建外键")) return;
        if (string.IsNullOrWhiteSpace(SelectedTableId) || NewFkParentTable is null)
        {
            return;
        }

        Table? childTable = _session.Document.FindTable(SelectedTableId);
        Table? parentTable = _session.Document.FindTable(NewFkParentTable.Id);
        TableKey? parentPk = parentTable?.GetPrimaryKey() ?? parentTable?.Keys.FirstOrDefault();
        if (childTable is null || parentTable is null || parentPk is null || parentPk.ColumnIds.Count == 0)
        {
            StatusMessage = "父表必须拥有有效主键或唯一键方可建立外键。";
            return;
        }

        string constraintName = string.IsNullOrWhiteSpace(NewFkConstraintName)
            ? $"FK_{childTable.Code}_{parentTable.Code}_{_session.Document.ForeignKeys.Count + 1}"
            : NewFkConstraintName.Trim();

        _session.ExecuteEdit($"建立外键 {constraintName}", doc =>
        {
            Table? targetChild = doc.FindTable(childTable.Id);
            Table? targetParent = doc.FindTable(parentTable.Id);
            if (targetChild is null || targetParent is null)
            {
                return;
            }

            List<ForeignKeyColumnPair> pairs = [];
            foreach (string parentColId in parentPk.ColumnIds)
            {
                Column? parentCol = targetParent.FindColumn(parentColId);
                if (parentCol is null)
                {
                    continue;
                }

                Column? childCol = targetChild.Columns.FirstOrDefault(c =>
                    string.Equals(c.Code, parentCol.Code, StringComparison.OrdinalIgnoreCase)
                    && c.LogicalType == parentCol.LogicalType);
                if (childCol is null)
                {
                    childCol = new Column
                    {
                        DisplayName = $"{targetParent.DisplayName}{parentCol.DisplayName}",
                        Code = $"{targetParent.Code}_{parentCol.Code}",
                        LogicalType = parentCol.LogicalType,
                        Length = parentCol.Length,
                        Precision = parentCol.Precision,
                        Scale = parentCol.Scale,
                        IsNullable = true
                    };
                    targetChild.Columns.Add(childCol);
                }

                pairs.Add(new ForeignKeyColumnPair { ParentColumnId = parentCol.Id, ChildColumnId = childCol.Id });
            }

            ForeignKey fk = new()
            {
                DisplayName = $"{targetChild.DisplayName}→{targetParent.DisplayName}",
                ConstraintName = constraintName,
                ParentTableId = targetParent.Id,
                ChildTableId = targetChild.Id,
                TargetKeyId = parentPk.Id,
                ColumnPairs = pairs,
                UpdateAction = NewFkUpdateAction,
                DeleteAction = NewFkDeleteAction
            };
            doc.ForeignKeys.Add(fk);

            foreach (Diagram diag in doc.Diagrams.Where(d => d.Kind == DiagramKind.PhysicalEr))
            {
                TableSymbol? cSym = diag.TableSymbols.FirstOrDefault(s => string.Equals(s.TableId, targetChild.Id, StringComparison.Ordinal));
                TableSymbol? pSym = diag.TableSymbols.FirstOrDefault(s => string.Equals(s.TableId, targetParent.Id, StringComparison.Ordinal));
                if (cSym is not null && pSym is not null)
                {
                    diag.ForeignKeySymbols.Add(new ForeignKeySymbol { ForeignKeyId = fk.Id, SourceTableSymbolId = cSym.Id, TargetTableSymbolId = pSym.Id });
                }
            }
        });

        NewFkConstraintName = string.Empty;
        StatusMessage = $"已创建外键约束 {constraintName}。";
    }

    /// <summary>删除指定外键。</summary>
    /// <param name="foreignKeyId">外键标识。</param>
    [RelayCommand]
    private void DeleteForeignKey(string? foreignKeyId)
    {
        if (!TryBeginModelEdit("删除外键")) return;
        if (!string.IsNullOrWhiteSpace(foreignKeyId))
        {
            WithNoteChoice("删除外键", foreignKeyId, shared => _session.DeleteForeignKey(foreignKeyId, shared));
        }
    }

    // ==================== CDM 概念数据模型命令 ====================

    /// <summary>在概念数据模型图中新建概念实体并自动选中。</summary>
    [RelayCommand]
    private void AddConceptualEntity()
    {
        if (!TryBeginModelEdit("新增实体")) return;
        EnsureDiagramOfKind(DiagramKind.ConceptualEr);
        int seq = _session.Document.ConceptualEntities.Count + 1;
        string id = _session.AddConceptualEntity($"概念实体_{seq}", $"Concept_{seq}", ActiveDiagramId, 72 + ((seq - 1) % 3) * 296, 72 + ((seq - 1) / 3) * 212);
        FocusCdmEntity(id);
        StatusMessage = $"已新建概念实体 Concept_{seq}。";
    }

    /// <summary>保存当前概念实体的名称、编码与注释。</summary>
    [RelayCommand]
    private void SaveCdmEntity()
    {
        if (!TryBeginModelEdit("保存实体")) return;
        if (!string.IsNullOrWhiteSpace(SelectedCdmEntityId))
        {
            _session.UpdateConceptualEntity(SelectedCdmEntityId, EditCdmDisplayName.Trim(), EditCdmCode.Trim(), EditCdmComment.Trim());
            StatusMessage = $"已保存概念实体“{EditCdmDisplayName.Trim()}”。";
        }
    }

    /// <summary>新建共享数据项（DataItem）并直接挂载到当前选中概念实体。</summary>
    [RelayCommand]
    private void AddAndAttachDataItem()
    {
        if (!TryBeginModelEdit("添加数据项")) return;
        if (string.IsNullOrWhiteSpace(SelectedCdmEntityId))
        {
            return;
        }

        int seq = _session.Document.DataItems.Count + 1;
        string name = string.IsNullOrWhiteSpace(NewDataItemName) ? $"业务属性_{seq}" : NewDataItemName.Trim();
        string code = string.IsNullOrWhiteSpace(NewDataItemCode) ? $"Attr_{seq}" : NewDataItemCode.Trim();
        if (_session.Document.FindConceptualEntity(SelectedCdmEntityId) is not { } owner) return;
        var item = new DataItem { DisplayName = name, Code = code, LogicalType = LogicalDataType.NVarChar, Length = 64 };
        var revised = owner.Clone();
        revised.Attributes.Add(new ConceptualAttribute { DataItemId = item.Id });
        try { _session.ApplyConceptualEntityProperties(revised, [item]); }
        catch (InvalidOperationException ex) { ShowFileError("添加概念实体属性", ex.Message); return; }
        NewDataItemName = string.Empty;
        NewDataItemCode = string.Empty;
        StatusMessage = $"已创建共享 DataItem “{name}”并绑定到当前概念实体。";
    }

    /// <summary>在当前概念实体与选定对端实体间建立概念关系（支持 M:N 多对多与 1:N）。</summary>
    [RelayCommand]
    private void CreateConceptualRelationship()
    {
        if (!TryBeginModelEdit("创建联系")) return;
        if (string.IsNullOrWhiteSpace(SelectedCdmEntityId) || NewCdmRelationTarget is null)
        {
            StatusMessage = "请先选中概念实体并选择对端实体。";
            return;
        }

        ConceptualEntity? source = _session.Document.FindConceptualEntity(SelectedCdmEntityId);
        if (source is null)
        {
            return;
        }

        string label = string.IsNullOrWhiteSpace(NewCdmRelationName)
            ? (NewCdmRelationIsManyToMany ? $"{source.DisplayName}-{NewCdmRelationTarget.DisplayName}(M:N)" : $"{source.DisplayName}关联{NewCdmRelationTarget.DisplayName}")
            : NewCdmRelationName.Trim();

        _session.AddConceptualRelationship(new ConceptualRelationship
        {
            DisplayName = label,
            Code = $"{source.Code}_{NewCdmRelationTarget.Code}",
            EntityOneId = source.Id,
            EntityTwoId = NewCdmRelationTarget.Id,
            OneToTwoCardinality = CardinalityKind.ZeroOrMany,
            TwoToOneCardinality = NewCdmRelationIsManyToMany ? CardinalityKind.ZeroOrMany : CardinalityKind.ExactlyOne
        });
        NewCdmRelationName = string.Empty;
        StatusMessage = $"已创建概念关系“{label}”。";
    }

    /// <summary>删除当前选中的概念实体。</summary>
    [RelayCommand]
    private void DeleteSelectedCdmEntity()
    {
        if (!TryBeginModelEdit("删除实体")) return;
        if (!string.IsNullOrWhiteSpace(SelectedCdmEntityId))
        {
            _session.DeleteConceptualEntity(SelectedCdmEntityId);
            ClearInspectorSelection();
            StatusMessage = "已删除概念实体（支持单步撤销）。";
        }
    }

    // ==================== BPM 业务流程图命令 ====================

    /// <summary>在 BPM 流程图中新增一条组织泳道。</summary>
    [RelayCommand]
    private void AddBpmLane()
    {
        if (!TryBeginModelEdit("新建泳道")) return;
        EnsureDiagramOfKind(DiagramKind.BusinessProcess);
        string[] palette = ["#1677FF", "#722ED1", "#13C2C2", "#FA8C16", "#52C41A"];
        int seq = _session.Document.BpmLanes.Count + 1;
        _session.AddBpmLane($"业务部门_{seq}", palette[(seq - 1) % palette.Length]);
        StatusMessage = $"已新建流程泳道“业务部门_{seq}”。";
    }

    /// <summary>向 BPM 流程图添加开始节点。</summary>
    [RelayCommand] private void AddBpmStartNode() => AddBpmNodeOfKind(BpmNodeKind.StartEvent, "开始");

    /// <summary>向 BPM 流程图添加标准业务流程活动节点。</summary>
    [RelayCommand] private void AddBpmProcessNode() => AddBpmNodeOfKind(BpmNodeKind.Process, $"流程活动_{_session.Document.BpmNodes.Count + 1}");

    /// <summary>向 BPM 流程图添加复合子流程节点。</summary>
    [RelayCommand] private void AddBpmSubProcessNode() => AddBpmNodeOfKind(BpmNodeKind.SubProcess, $"子流程_{_session.Document.BpmNodes.Count + 1}");

    /// <summary>向 BPM 流程图添加菱形条件决策网关节点。</summary>
    [RelayCommand] private void AddBpmDecisionNode() => AddBpmNodeOfKind(BpmNodeKind.Decision, "条件判断?");

    /// <summary>向 BPM 流程图添加圆柱形数据/业务资源节点。</summary>
    [RelayCommand] private void AddBpmResourceNode() => AddBpmNodeOfKind(BpmNodeKind.Resource, $"数据资源_{_session.Document.BpmNodes.Count + 1}");

    /// <summary>向 BPM 流程图添加结束节点。</summary>
    [RelayCommand] private void AddBpmEndNode() => AddBpmNodeOfKind(BpmNodeKind.EndEvent, "结束");

    /// <summary>保存当前选中 BPM 流程节点属性。</summary>
    [RelayCommand]
    private void SaveBpmNode()
    {
        if (!TryBeginModelEdit("保存流程节点")) return;
        if (!string.IsNullOrWhiteSpace(SelectedBpmNodeId))
        {
            _session.UpdateBpmNode(SelectedBpmNodeId, EditBpmNodeName.Trim(), EditBpmNodePerformer.Trim(), EditBpmNodeDescription.Trim(), EditBpmNodeLane?.Id);
            StatusMessage = $"已更新流程节点“{EditBpmNodeName.Trim()}”。";
        }
    }

    /// <summary>从当前选中流程节点向目标节点创建控制流或资源流连线。</summary>
    [RelayCommand]
    private void CreateBpmFlow()
    {
        if (!TryBeginModelEdit("创建流程连线")) return;
        if (string.IsNullOrWhiteSpace(SelectedBpmNodeId) || NewBpmFlowTarget is null)
        {
            StatusMessage = "请先选中起点流程节点并在下拉框选择终点节点。";
            return;
        }

        _session.AddBpmFlow(new BpmFlow
        {
            SourceNodeId = SelectedBpmNodeId,
            TargetNodeId = NewBpmFlowTarget.Id,
            Label = NewBpmFlowLabel.Trim(),
            ConditionExpression = NewBpmFlowLabel.Trim(),
            IsResourceFlow = NewBpmFlowIsResource
        });
        NewBpmFlowLabel = string.Empty;
        StatusMessage = "已创建流程流转连线。";
    }

    /// <summary>删除当前选中的 BPM 流程节点。</summary>
    [RelayCommand]
    private void DeleteSelectedBpmNode()
    {
        if (!TryBeginModelEdit("删除流程节点")) return;
        if (!string.IsNullOrWhiteSpace(SelectedBpmNodeId))
        {
            _session.DeleteBpmNode(SelectedBpmNodeId);
            ClearInspectorSelection();
            StatusMessage = "已删除流程节点（可撤销）。";
        }
    }

    // ==================== OOM 面向对象 UML 类图命令 ====================

    /// <summary>新建 UML 具体类。</summary>
    [RelayCommand] private void AddOomClass() => AddOomClassifierOfKind(OomClassifierKind.Class, "DomainService");

    /// <summary>新建 UML 接口。</summary>
    [RelayCommand] private void AddOomInterface() => AddOomClassifierOfKind(OomClassifierKind.Interface, "IService");

    /// <summary>新建 UML 抽象类。</summary>
    [RelayCommand] private void AddOomAbstractClass() => AddOomClassifierOfKind(OomClassifierKind.AbstractClass, "AbstractHandler");

    /// <summary>新建 UML 枚举。</summary>
    [RelayCommand] private void AddOomEnum() => AddOomClassifierOfKind(OomClassifierKind.Enum, "StatusKind");

    /// <summary>保存当前选中 UML 分类器属性。</summary>
    [RelayCommand]
    private void SaveOomClassifier()
    {
        if (!TryBeginModelEdit("保存分类器")) return;
        if (!string.IsNullOrWhiteSpace(SelectedOomClassifierId))
        {
            _session.UpdateOomClassifier(SelectedOomClassifierId, EditOomName.Trim(), EditOomDisplayName.Trim(), EditOomNamespace.Trim(), EditOomKind, EditOomComment.Trim());
            StatusMessage = $"已保存 UML 分类器“{EditOomName.Trim()}”。";
        }
    }

    /// <summary>为当前 UML 分类器新增属性字段或枚举项。</summary>
    [RelayCommand]
    private void AddOomAttributeToSelected()
    {
        if (!TryBeginModelEdit("新增属性")) return;
        if (string.IsNullOrWhiteSpace(SelectedOomClassifierId))
        {
            return;
        }

        string name = string.IsNullOrWhiteSpace(NewOomAttrName) ? $"Property{_session.Document.FindOomClassifier(SelectedOomClassifierId)?.Attributes.Count + 1}" : NewOomAttrName.Trim();
        string type = string.IsNullOrWhiteSpace(NewOomAttrType) ? "string" : NewOomAttrType.Trim();
        _session.AddOomAttribute(SelectedOomClassifierId, new OomAttribute { Name = name, DataType = type });
        NewOomAttrName = string.Empty;
        StatusMessage = $"已添加 UML 属性 {name} : {type}。";
    }

    /// <summary>为当前 UML 分类器新增操作方法。</summary>
    [RelayCommand]
    private void AddOomOperationToSelected()
    {
        if (!TryBeginModelEdit("新增操作")) return;
        if (string.IsNullOrWhiteSpace(SelectedOomClassifierId))
        {
            return;
        }

        string name = string.IsNullOrWhiteSpace(NewOomOpName) ? "Handle" : NewOomOpName.Trim();
        string ret = string.IsNullOrWhiteSpace(NewOomOpReturnType) ? "void" : NewOomOpReturnType.Trim();
        _session.AddOomOperation(SelectedOomClassifierId, new OomOperation { Name = name, ReturnType = ret });
        NewOomOpName = string.Empty;
        StatusMessage = $"已添加 UML 方法 {name}() : {ret}。";
    }

    /// <summary>在当前 UML 分类器与目标分类器间建立继承/实现/组合/聚合/关联/依赖关系。</summary>
    [RelayCommand]
    private void CreateOomRelationship()
    {
        if (!TryBeginModelEdit("创建关系")) return;
        if (string.IsNullOrWhiteSpace(SelectedOomClassifierId) || NewOomRelTarget is null)
        {
            return;
        }

        _session.AddOomRelationship(new OomRelationship
        {
            Name = NewOomRelKind.ToString().ToLowerInvariant(),
            SourceClassifierId = SelectedOomClassifierId,
            TargetClassifierId = NewOomRelTarget.Id,
            Kind = NewOomRelKind
        });
        StatusMessage = $"已创建 UML {NewOomRelKind} 关系。";
    }

    /// <summary>删除当前选中的 UML 分类器。</summary>
    [RelayCommand]
    private void DeleteSelectedOomClassifier()
    {
        if (!TryBeginModelEdit("删除分类器")) return;
        if (!string.IsNullOrWhiteSpace(SelectedOomClassifierId))
        {
            _session.DeleteOomClassifier(SelectedOomClassifierId);
            ClearInspectorSelection();
            StatusMessage = "已删除 UML 分类器（可撤销）。";
        }
    }

    // ==================== 跨模型转换流水线（CDM → LDM → PDM → OOM） ====================

    /// <summary>执行 CDM → LDM 正向转换（自动展开 DataItem 并将 M:N 多对多拆解为关联中间实体）。</summary>
    [RelayCommand]
    private void TransformConceptualToLogical()
    {
        if (!TryBeginModelEdit("转换为逻辑模型")) return;
        _session.TransformConceptualToLogical(_cdmToLdmTransformer);
        Diagram? ldmDiag = _session.Document.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.LogicalEr);
        if (ldmDiag is not null)
        {
            SwitchToDiagram(ldmDiag.Id);
        }

        StatusMessage = "已完成 CDM → LDM 转换：共享 DataItem 已展开，M:N 多对多关系已自动拆解为关联实体。";
    }

    /// <summary>新增逻辑实体并自动放置到 LDM 图纸。</summary>
    [RelayCommand]
    private void AddLogicalEntity()
    {
        if (!TryBeginModelEdit("新建逻辑实体")) return;
        string displayName = string.IsNullOrWhiteSpace(NewLogicalEntityName) ? $"逻辑实体_{_session.Document.LogicalEntities.Count + 1}" : NewLogicalEntityName.Trim();
        string code = string.IsNullOrWhiteSpace(NewLogicalEntityCode) ? $"LogicalEntity_{_session.Document.LogicalEntities.Count + 1}" : NewLogicalEntityCode.Trim();
        _session.AddLogicalEntity(displayName, code, ActiveDiagramId, null, null);
        NewLogicalEntityName = string.Empty;
        NewLogicalEntityCode = string.Empty;
        EnsureDiagramOfKind(DiagramKind.LogicalEr);
        StatusMessage = $"已新增逻辑实体“{displayName} ({code})”。";
    }

    /// <summary>执行 LDM → PDM 正向转换并切换至生成的物理视图。</summary>
    [RelayCommand]
    private void TransformLogicalToPhysical()
    {
        if (!TryBeginModelEdit("转换为物理模型")) return;
        _session.TransformLogicalToPhysical(_ldmToPdmTransformer, ActiveDiagramId);
        Diagram? converted = _session.Document.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.PhysicalEr && d.Id == _session.Document.DefaultDiagramId)
            ?? _session.Document.Diagrams.FirstOrDefault(d => d.Name == "逻辑转换物理视图");
        if (converted is not null)
        {
            SwitchToDiagram(converted.Id);
        }

        StatusMessage = "已完成 LDM → PDM 正向转换，所有表与外键均保留 SourceObjectId 溯源。";
    }

    /// <summary>执行 PDM → OOM 正向转换并切换至 UML 类图及源码生成视图。</summary>
    [RelayCommand]
    private void TransformPhysicalToOom()
    {
        if (!TryBeginModelEdit("转换为面向对象模型")) return;
        _session.TransformPhysicalToOom(_pdmToOomTransformer);
        Diagram? uml = _session.Document.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.UmlClass);
        if (uml is not null)
        {
            SwitchToDiagram(uml.Id);
        }

        StatusMessage = "已完成 PDM → OOM 转换，UML 类图与多语言源码已同步生成。";
    }

    // ==================== DDL、源码生成、报表、SQL 逆向与 多格式导入 ====================

    /// <summary>复制 DDL 脚本到剪贴板。</summary>
    [RelayCommand]
    private async Task CopyDdlToClipboardAsync()
    {
        bool ok = await _platformService.CopyToClipboardAsync(DdlPreviewScript);
        StatusMessage = ok ? "已复制完整 DDL 脚本到剪贴板。" : "剪贴板不可用，请直接从预览区复制。";
    }

    /// <summary>复制 OOM 生成的 C#/Java/TypeScript 源码到剪贴板。</summary>
    [RelayCommand]
    private async Task CopyGeneratedCodeAsync()
    {
        bool ok = await _platformService.CopyToClipboardAsync(GeneratedCodePreview);
        StatusMessage = ok ? $"已复制 {SelectedCodeLanguage} 源码到剪贴板。" : "剪贴板不可用。";
    }

    /// <summary>导出 OOM 生成源码为 .cs / .java / .ts 文件。</summary>
    [RelayCommand]
    private async Task ExportGeneratedCodeAsync()
    {
        string ext = SelectedCodeLanguage switch
        {
            TargetCodeLanguage.Java => "java",
            TargetCodeLanguage.TypeScript => "ts",
            _ => "cs"
        };
        string fileName = $"{SanitizeFileName(_session.Document.DisplayName)}_Models.{ext}";
        (string FileName, string? LocalPath)? saved = await ExportTextFileAsync($"导出 {SelectedCodeLanguage} 源码", fileName, ext, GeneratedCodePreview);
        if (saved is not null)
        {
            StatusMessage = $"已导出源码文件：{saved.Value.FileName}";
        }
    }

    /// <summary>复制全模型设计说明书报表。</summary>
    [RelayCommand]
    private async Task CopyReportAsync()
    {
        bool ok = await _platformService.CopyToClipboardAsync(ReportPreviewText);
        StatusMessage = ok ? $"已复制 {SelectedReportFormat} 报表到剪贴板。" : "剪贴板不可用。";
    }

    /// <summary>导出全模型设计说明书为 .md 或 .html 文件。</summary>
    [RelayCommand]
    private async Task ExportReportAsync()
    {
        string ext = SelectedReportFormat == ReportFormat.Html ? "html" : "md";
        string fileName = $"{SanitizeFileName(_session.Document.DisplayName)}_DesignReport.{ext}";
        (string FileName, string? LocalPath)? saved = await ExportTextFileAsync("导出模型设计说明书报表", fileName, ext, ReportPreviewText);
        if (saved is not null)
        {
            StatusMessage = $"已导出模型报表：{saved.Value.FileName}";
        }
    }

    /// <summary>打开当前活动图纸的分页打印预览与 PDF 导出面板。</summary>
    [RelayCommand]
    private void OpenPrintPreview()
    {
        Diagram? active = string.IsNullOrWhiteSpace(ActiveDiagramId)
            ? _session.Document.Diagrams.FirstOrDefault()
            : _session.Document.FindDiagram(ActiveDiagramId);
        if (active is null)
        {
            return;
        }

        PrintPreview.Open(active, CanvasNodes, CanvasEdges, _sourceFile ?? _session.FilePath, CanvasShapeNodes, CanvasGenericEdges);
    }

    /// <summary>打开另一份模型 JSON 文件并与当前模型按稳定 ID 进行版本差异比较。</summary>
    [RelayCommand]
    private async Task CompareJsonModelAsync()
    {
        (string FileName, string? LocalPath, string Content)? picked = await ReadTextFileAsync(
            "选择用于版本比较的模型 JSON 文件",
            ["*.json", "*.mdl.json"]);

        if (picked is null)
        {
            return;
        }

        DocumentLoadResult loaded = _serializer.DeserializeFromJson(picked.Value.Content);
        _externalDiagnostics.Clear();
        _externalDiagnostics.AddRange(loaded.Diagnostics);
        if (loaded.Document is null)
        {
            ShowLoadFailure($"比较文件“{picked.Value.FileName}”", loaded.Diagnostics);
            return;
        }

        ModelDiffResult diff = _diffService.CompareDocuments(
            _session.Document,
            loaded.Document,
            DiffMatchStrategy.ByStableId,
            $"模型版本比较 ({picked.Value.FileName})");
        LoadDiffPreview(diff);
        RefreshDiagnostics();
        SelectedBottomTabIndex = 2;
        StatusMessage = $"已完成与“{picked.Value.FileName}”的按稳定 ID 差异比较，共 {diff.Items.Count} 项差异。";
    }

    /// <summary>通过已注入的实库目录读取器执行只读元数据扫描并生成差异预览，读取后立即清空连接字符串。</summary>
    [RelayCommand]
    private async Task ReadLiveCatalogAsync()
    {
        if (_liveDatabaseCatalogReader is null)
        {
            StatusMessage = "当前运行宿主未配置实库目录读取器，可使用 SQL 脚本逆向功能。";
            return;
        }

        string conn = CatalogConnectionString;
        string? schema = string.IsNullOrWhiteSpace(CatalogSchema) ? null : CatalogSchema.Trim();
        CatalogConnectionString = string.Empty;

        try
        {
            var target = CurrentDocument;
            var dialect = CatalogDialect;
            DatabaseCatalogSnapshot snapshot = await _liveDatabaseCatalogReader.ReadAsync(dialect, conn, schema);
            if (target != CurrentDocument || CatalogDialect != dialect || snapshot.Dialect != dialect)
            {
                StatusMessage = "目录或目标模型已改变，请重新扫描。";
                return;
            }
            _externalDiagnostics.Clear();
            _externalDiagnostics.AddRange(snapshot.Diagnostics);
            ModelDiffResult diff = _diffService.CompareWithSnapshot(_session.Document, snapshot);
            LoadDiffPreview(diff);
            RefreshDiagnostics();
            SelectedBottomTabIndex = 2;
            StatusMessage = $"已从实库读取 {snapshot.Tables.Count} 张表与 {snapshot.ForeignKeys.Count} 个外键，请确认差异后合并。";
        }
        catch (Exception ex)
        {
            ShowFileError("读取数据库目录", ex.Message);
        }
    }

    /// <summary>执行“生成 SQL → 逆向目录解析 → 差异比较”往返验证。</summary>
    [RelayCommand]
    private void RunSqlRoundTripVerification()
    {
        DatabaseCatalogSnapshot snapshot = _catalogReader.ParseFromSqlScript(DdlPreviewScript, SelectedDialect, $"往返逆向验证 ({SelectedDialect})");
        _externalDiagnostics.Clear();
        _externalDiagnostics.AddRange(snapshot.Diagnostics);
        ModelDiffResult diff = _diffService.CompareWithSnapshot(_session.Document, snapshot);
        LoadDiffPreview(diff);
        RefreshDiagnostics();
        SelectedBottomTabIndex = 2;
        StatusMessage = diff.Items.Count == 0
            ? $"SQL 往返验证通过：{snapshot.Tables.Count} 张表、{snapshot.ForeignKeys.Count} 个外键完全一致。"
            : $"SQL 往返比较完成：检出 {diff.Items.Count} 项差异。";
    }

    /// <summary>解析输入框中的 SQL DDL 并生成差异预览。</summary>
    [RelayCommand]
    private void ReverseEngineerFromSqlInput()
    {
        if (string.IsNullOrWhiteSpace(ReverseSqlInput))
        {
            ReverseSqlInput = BuildSampleReverseSql();
        }

        DatabaseCatalogSnapshot snapshot = _catalogReader.ParseFromSqlScript(ReverseSqlInput, SelectedDialect, $"逆向 SQL ({SelectedDialect})");
        _externalDiagnostics.Clear();
        _externalDiagnostics.AddRange(snapshot.Diagnostics);
        LoadDiffPreview(_diffService.CompareWithSnapshot(_session.Document, snapshot));
        RefreshDiagnostics();
        SelectedBottomTabIndex = 2;
        StatusMessage = $"已逆向提取 {snapshot.Tables.Count} 张表与 {snapshot.ForeignKeys.Count} 个外键。";
    }

    /// <summary>跨平台打开 .sql 文件执行逆向目录解析。</summary>
    [RelayCommand]
    private async Task OpenSqlFileForReverseAsync()
    {
        (string FileName, string? LocalPath, string Content)? picked = await ReadTextFileAsync("选择要逆向导入的 SQL DDL 脚本", ["*.sql"]);
        if (picked is null)
        {
            return;
        }

        ReverseSqlInput = picked.Value.Content;
        DatabaseCatalogSnapshot snapshot = _catalogReader.ParseFromSqlScript(picked.Value.Content, SelectedDialect, picked.Value.FileName);
        _externalDiagnostics.Clear();
        _externalDiagnostics.AddRange(snapshot.Diagnostics);
        LoadDiffPreview(_diffService.CompareWithSnapshot(_session.Document, snapshot));
        RefreshDiagnostics();
        SelectedBottomTabIndex = 2;
        StatusMessage = $"已逆向解析“{picked.Value.FileName}”。";
    }

    /// <summary>跨平台打开 文件（自动识别 .pdm / .cdm / .ldm / .prj XML）。</summary>
    [RelayCommand]
    private async Task ImportPdmFileAsync()
    {
        (string FileName, string? LocalPath, string Content)? picked = await ReadTextFileAsync(
            "导入模型文件 (.pdm / .cdm / .ldm / .prj)",
            ["*.pdm", "*.cdm", "*.ldm", "*.prj", "*.xml"]);

        if (picked is not null)
        {
            ExecuteModelXmlImport(picked.Value.Content, picked.Value.FileName, applyDirectly: true);
        }
    }

    /// <summary>一键导入内置标准 PDM 样例。</summary>
    [RelayCommand]
    private void ImportBuiltInStandardPdmSample() => ExecuteModelXmlImport(PdmSampleLibrary.GetStandardProjectPdmXml(), "BuiltIn/project.pdm", applyDirectly: true);

    /// <summary>一键导入内置标准 CDM 样例（含 DataItem 与 M:N 多对多）。</summary>
    [RelayCommand]
    private void ImportBuiltInCdmSample() => ExecuteModelXmlImport(PdmSampleLibrary.GetStandardCdmXml(), "BuiltIn/project.cdm", applyDirectly: true);

    /// <summary>一键导入内置 PRJ 多模型项目依赖样例。</summary>
    [RelayCommand]
    private void ImportBuiltInPrjSample() => ExecuteModelXmlImport(PdmSampleLibrary.GetStandardPrjXml(), "BuiltIn/enterprise.prj", applyDirectly: true);

    /// <summary>一键运行包含坏引用/未知类型/Shortcut 的 PDM 诊断压力样例。</summary>
    [RelayCommand]
    private void ImportBuiltInDiagnosticPdmSample() => ExecuteModelXmlImport(PdmSampleLibrary.GetDiagnosticStressPdmXml(), "BuiltIn/diagnostic-stress.pdm", applyDirectly: false);

    /// <summary>应用差异预览中勾选确认的变更条目。</summary>
    [RelayCommand]
    private void ApplySelectedDiffChanges()
    {
        if (!TryBeginModelEdit("合并模型差异")) return;
        List<ModelDiffItem> selected = DiffItems.Where(i => i.IsSelected).Select(i => i.SourceItem).ToList();
        if (selected.Count == 0)
        {
            StatusMessage = "请先勾选至少一项变更。";
            return;
        }

        try
        {
            _session.ApplyDiffItems(selected, DiffSourceTitle);
        }
        catch (InvalidOperationException ex)
        {
            // 会话已丢弃不一致的工作副本，保留所选差异供用户补选依赖并重试。
            ShowFileError("合并模型差异", ex.Message);
            return;
        }
        DiffItems.Clear();
        DiffStatsSummary = $"已一次性合并 {selected.Count} 项变更（可单步撤销）。";
        StatusMessage = $"已合并 {selected.Count} 项差异变更。";
    }

    /// <summary>点击诊断列表定位到问题模型对象。</summary>
    /// <param name="diagnostic">被点击的诊断项。</param>
    [RelayCommand]
    private void JumpToDiagnosticTarget(DiagnosticItemViewModel? diagnostic)
    {
        if (diagnostic is null) return;
        if (diagnostic.TargetObjectId is not { } targetId)
        {
            StatusMessage = $"{diagnostic.Location} · {diagnostic.Message}";
            return;
        }

        Table? table = FindDiagnosticTable(targetId);
        SelectDiagnosticDiagram(table?.Id ?? targetId);
        if (table is not null)
        {
            EnsureDiagramOfKind(DiagramKind.PhysicalEr);
            FocusTable(table.Id);
            SelectedInspectorKey = SelectedTableKeys.FirstOrDefault(k => k.Id == targetId);
            SelectedInspectorIndex = SelectedTableIndexes.FirstOrDefault(i => i.Id == targetId);
            TableInspectorTab = SelectedInspectorKey is not null || SelectedInspectorIndex is not null ? 1 : 0;
            if (table.FindColumn(targetId) is not null)
                SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => c.Id == targetId);
            IsInspectorVisible = true;
        }
        else if (_session.Document.FindConceptualEntity(diagnostic.TargetObjectId) is not null)
        {
            EnsureDiagramOfKind(DiagramKind.ConceptualEr);
            FocusCdmEntity(diagnostic.TargetObjectId);
        }
        else if (_session.Document.FindBpmNode(diagnostic.TargetObjectId) is not null)
        {
            EnsureDiagramOfKind(DiagramKind.BusinessProcess);
            FocusBpmNode(diagnostic.TargetObjectId);
        }
        else if (_session.Document.FindOomClassifier(diagnostic.TargetObjectId) is not null)
        {
            EnsureDiagramOfKind(DiagramKind.UmlClass);
            FocusOomClassifier(diagnostic.TargetObjectId);
        }
        else if (_session.Document.FindForeignKey(diagnostic.TargetObjectId) is not null)
        {
            var fk = _session.Document.FindForeignKey(targetId)!;
            if (_session.Document.FindTable(fk.ChildTableId) is not null)
            {
                FocusTable(fk.ChildTableId);
                IsInspectorVisible = true;
            }
            SelectForeignKey(diagnostic.TargetObjectId);
            TableInspectorTab = 2;
            SelectedInspectorReference = ForeignKeys.FirstOrDefault(f => f.Id == targetId);
        }
        else if (_session.Document.FindDiagram(targetId) is { } diagram)
        {
            SwitchToDiagram(diagram.Id);
        }
        else
        {
            StatusMessage = $"{diagnostic.Location} · {diagnostic.Message}";
        }
    }

    // ==================== 内部辅助逻辑与全模型投影 ====================

    private void CreateAndSwitchDiagram(DiagramKind kind, string prefix, string? bpmDiagramType = null)
    {
        if (!TryBeginModelEdit("新建图纸")) return;
        int seq = _session.Document.Diagrams.Count + 1;
        string diagramId = _session.AddDiagram($"{prefix}_{seq}", $"自定义 {kind} 建模图纸", kind, bpmDiagramType);
        SwitchToDiagram(diagramId);
        StatusMessage = $"已创建并切换至新图纸“{prefix}_{seq}”。";
    }

    private void SwitchToDiagram(string diagramId)
    {
        Diagram? diagram = _session.Document.FindDiagram(diagramId);
        if (diagram is null)
        {
            return;
        }

        ActiveDiagramId = diagram.Id;
        ActiveDiagramKind = diagram.Kind;
        RefreshDiagramTabs();
        RefreshCanvasProjection();
        SetStatus("DiagramSwitched", diagram.Name, diagram.Kind);
    }

    private void EnsureDiagramOfKind(DiagramKind kind)
    {
        if (ActiveDiagramKind == kind && !string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        Diagram? match = _session.Document.Diagrams.FirstOrDefault(d => d.Kind == kind);
        if (match is not null)
        {
            ActiveDiagramId = match.Id;
            ActiveDiagramKind = match.Kind;
            RefreshDiagramTabs();
        }
    }

    private void AddBpmNodeOfKind(BpmNodeKind kind, string name)
    {
        if (!TryBeginModelEdit("新增流程节点")) return;
        EnsureDiagramOfKind(DiagramKind.BusinessProcess);
        BpmLane? lane = _session.Document.BpmLanes.FirstOrDefault();
        int count = _session.Document.BpmNodes.Count;
        double x = 140 + (count % 4) * 210;
        double y = (lane?.Y ?? 40) + 42 + (count / 4) * 140;
        string nodeId = _session.AddBpmNode(name, kind, lane?.Id, ActiveDiagramId, x, y);
        FocusBpmNode(nodeId);
        StatusMessage = $"已添加 BPM 流程节点“{name} ({kind})”。";
    }

    private void AddOomClassifierOfKind(OomClassifierKind kind, string baseName)
    {
        if (!TryBeginModelEdit("新增分类器")) return;
        EnsureDiagramOfKind(DiagramKind.UmlClass);
        int seq = _session.Document.OomClassifiers.Count + 1;
        string name = $"{baseName}{seq}";
        string id = _session.AddOomClassifier(name, $"{kind}_{seq}", kind, "Enterprise.Domain", ActiveDiagramId, 72 + ((seq - 1) % 3) * 304, 64 + ((seq - 1) / 3) * 230);
        FocusOomClassifier(id);
        StatusMessage = $"已新建 UML {kind} “{name}”。";
    }

    private void ExecuteModelXmlImport(string xmlContent, string sourceName, bool applyDirectly)
    {
        if (applyDirectly && !TryBeginModelEdit("导入并替换模型")) return;
        PdmImportResult importResult = _pdImporter.ImportFromXml(xmlContent, sourceName);
        _externalDiagnostics.Clear();
        _externalDiagnostics.AddRange(importResult.Diagnostics);

        if (importResult.Document is null)
        {
            ShowLoadFailure($"导入模型文件“{sourceName}”", importResult.Diagnostics);
            return;
        }

        if (importResult.Document.Kind == ModelKind.Physical)
        {
            LoadDiffPreview(_diffService.CompareDocuments(_session.Document, importResult.Document, DiffMatchStrategy.ByQualifiedName, $"PDM 导入 ({sourceName})"));
        }

        if (applyDirectly)
        {
            _session.ApplyImportedDocument(importResult.Document, $"导入模型文件 ({sourceName})");
            ActiveDiagramId = CurrentDocument.ResolveDefaultDiagram()?.Id;
            RefreshAllProjections();
            SelectFirstAvailableTable();
            StatusMessage = $"已导入“{sourceName}”（类型：{importResult.Document.Kind}，{importResult.ImportedDiagramCount} 张图纸，{importResult.ImportedSymbolCount} 个符号，{importResult.Diagnostics.Count} 条诊断）。";
        }
        else
        {
            RefreshDiagnostics();
            SelectedBottomTabIndex = 0;
            StatusMessage = $"已完成“{sourceName}”兼容性诊断分析，检出 {importResult.Diagnostics.Count} 条定位诊断。";
        }
    }

    private void OnSessionDocumentChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(AllowDataItemReuse));
        OnPropertyChanged(nameof(UniqueDataItemCode));
        ResetCheckForNewModel();
        // 当底层文档发生编辑或撤销后，先前基于旧快照生成的差异预览已过期，需自动失效以防错合并
        if (_diffBaselineDocument is not null && !ReferenceEquals(_diffBaselineDocument, _session.Document))
        {
            _diffBaselineDocument = null;
            DiffItems.Clear();
        }

        RefreshAllProjections();
    }

    private void RefreshAllProjections()
    {
        _suppressSelectionSideEffects = true;
        try
        {
            ModelDocument doc = _session.Document;
            DocumentDisplayName = doc.DisplayName;
            OnPropertyChanged(nameof(CanOpenDatabaseGeneration));
            SelectedDialect = doc.TargetDialect;
            DialectVersion = doc.TargetDialectVersion;
            DirtyIndicatorText = _session.IsDirty ? "● 未保存修改" : "✓ 已保存";

            OnPropertyChanged(nameof(DocumentTabTitle));
            OnPropertyChanged(nameof(DocumentBadge));
            OnPropertyChanged(nameof(DocumentTabBadgeTitle));
            OnPropertyChanged(nameof(HasUnsavedChanges));
            OnPropertyChanged(nameof(CanUndo));
            OnPropertyChanged(nameof(CanRedo));
            OnPropertyChanged(nameof(UndoTooltip));
            OnPropertyChanged(nameof(RedoTooltip));

            // 仅首次打开或当前图纸已不存在时回到默认图纸，普通编辑和撤销不切换画布。
            Diagram? activeDiagram = (ActiveDiagramId is { } id ? doc.FindDiagram(id) : null) ?? doc.ResolveDefaultDiagram();
            ActiveDiagramId = activeDiagram?.Id;
            ActiveDiagramKind = activeDiagram?.Kind ?? DiagramKind.PhysicalEr;

            SyncCollection(AllTables, doc.Tables);
            SyncCollection(AllConceptualEntities, doc.ConceptualEntities);
            SyncCollection(AllDataItems, doc.DataItems);
            SyncCollection(AllBpmLanes, doc.BpmLanes);
            SyncCollection(AllBpmNodes, doc.BpmNodes);
            SyncCollection(AllOomClassifiers, doc.OomClassifiers.Where(c => c.Kind is not (OomClassifierKind.Actor or OomClassifierKind.UseCase)));

            NewFkParentTable ??= doc.Tables.FirstOrDefault();
            NewCdmRelationTarget ??= doc.ConceptualEntities.FirstOrDefault();
            NewBpmFlowTarget ??= doc.BpmNodes.FirstOrDefault();
            NewOomRelTarget ??= doc.OomClassifiers.FirstOrDefault();

            RefreshDiagramTabs();
            RefreshExplorer();
            RefreshBrowserTree();
            RefreshForeignKeys();
            RefreshLogicalEntities();
            RefreshRequirementsAndRevisions();
            LoadDbmsProfileEditor();
            RefreshGovernanceAndRepositoryCollections();
            RefreshActiveInspector();
            RefreshCanvasProjection();
            RefreshOutputsAndDiagnostics();
            SyncToolboxActiveHighlight();
        }
        finally
        {
            _suppressSelectionSideEffects = false;
        }
    }

    private void RefreshDiagramTabs()
    {
        Diagrams.Clear();
        foreach (Diagram diagram in _session.Document.Diagrams)
        {
            Diagrams.Add(new DiagramTabViewModel
            {
                Id = diagram.Id,
                Name = diagram.Name,
                SymbolCountText = $"{diagram.TotalNodeCount} 图元"
            });
        }

        SelectedDiagramTab = Diagrams.FirstOrDefault(tab => string.Equals(tab.Id, ActiveDiagramId, StringComparison.Ordinal))
            ?? Diagrams.FirstOrDefault();
        OnPropertyChanged(nameof(SupportsDefaultDiagram));
        OnPropertyChanged(nameof(IsActiveDiagramDefault));
        SetDefaultDiagramCommand.NotifyCanExecuteChanged();
    }

    private void RefreshExplorer()
    {
        const string keyword = "";
        ExplorerItems.Clear();

        foreach (Diagram d in _session.Document.Diagrams)
        {
            if (MatchesKeyword(keyword, d.Name, d.Description, d.Kind.ToString()))
            {
                ExplorerItems.Add(new ExplorerItemViewModel { ObjectId = d.Id, Category = "Diagram", BadgeText = "图", BadgeColor = "cyan", Title = d.Name, Subtitle = $"{d.Kind} ({d.TotalNodeCount} 图元)" });
            }
        }

        foreach (ConceptualEntity e in _session.Document.ConceptualEntities)
        {
            if (MatchesKeyword(keyword, e.DisplayName, e.Code))
            {
                ExplorerItems.Add(new ExplorerItemViewModel { ObjectId = e.Id, Category = "CdmEntity", BadgeText = "CDM", BadgeColor = "cyan", Title = e.DisplayName, Subtitle = $"{e.Code} ({e.Attributes.Count} 属性)" });
            }
        }

        foreach (LogicalEntity le in _session.Document.LogicalEntities)
        {
            if (MatchesKeyword(keyword, le.DisplayName, le.Code))
            {
                ExplorerItems.Add(new ExplorerItemViewModel { ObjectId = le.Id, Category = "LogicalEntity", BadgeText = "LDM", BadgeColor = "purple", Title = le.DisplayName, Subtitle = $"{le.Code} ({le.Attributes.Count} 属性)" });
            }
        }

        foreach (Table t in _session.Document.Tables)
        {
            if (MatchesKeyword(keyword, t.DisplayName, t.Code, t.Schema))
            {
                ExplorerItems.Add(new ExplorerItemViewModel { ObjectId = t.Id, Category = "Table", BadgeText = "表", BadgeColor = "blue", Title = t.DisplayName, Subtitle = $"{t.GetQualifiedCode()} ({t.Columns.Count} 列)" });
            }
        }

        foreach (DatabaseView v in _session.Document.Views)
        {
            if (MatchesKeyword(keyword, v.DisplayName, v.Code))
            {
                ExplorerItems.Add(new ExplorerItemViewModel { ObjectId = v.Id, Category = "View", BadgeText = "视", BadgeColor = "green", Title = v.DisplayName, Subtitle = v.GetQualifiedCode() });
            }
        }

        foreach (BpmNode node in _session.Document.BpmNodes)
        {
            if (MatchesKeyword(keyword, node.Name, node.Code, node.Performer))
            {
                ExplorerItems.Add(new ExplorerItemViewModel { ObjectId = node.Id, Category = "BpmNode", BadgeText = "流", BadgeColor = "orange", Title = node.Name, Subtitle = $"{node.Kind} · {node.Performer}" });
            }
        }

        foreach (OomClassifier cls in _session.Document.OomClassifiers)
        {
            if (MatchesKeyword(keyword, cls.Name, cls.DisplayName, cls.Namespace))
            {
                ExplorerItems.Add(new ExplorerItemViewModel { ObjectId = cls.Id, Category = "OomClassifier", BadgeText = "UML", BadgeColor = "geekblue", Title = cls.Name, Subtitle = $"{cls.Kind} · {cls.Namespace}" });
            }
        }

        foreach (ForeignKey fk in _session.Document.ForeignKeys)
        {
            if (MatchesKeyword(keyword, fk.DisplayName, fk.ConstraintName))
            {
                ExplorerItems.Add(new ExplorerItemViewModel { ObjectId = fk.Id, Category = "ForeignKey", BadgeText = "FK", BadgeColor = "purple", Title = fk.ConstraintName, Subtitle = fk.DisplayName });
            }
        }
    }

    private void RefreshCanvasProjection()
    {
        ModelDocument doc = _session.Document;
        Diagram? diagram = string.IsNullOrWhiteSpace(ActiveDiagramId) ? doc.Diagrams.FirstOrDefault() : doc.FindDiagram(ActiveDiagramId);
        if (diagram is null)
        {
            CanvasNodes = [];
            CanvasEdges = [];
            CanvasLanes = [];
            CanvasShapeNodes = [];
            CanvasSequenceFrames = [];
            CanvasGenericEdges = [];
            CanvasNoteLinks = [];
            CanvasAnnotations = [];
            return;
        }

        DiagramDisplayPreferences prefs = diagram.DisplayPreferences ?? new DiagramDisplayPreferences();
        CanvasDisplayPreferences = prefs.Clone();

        // 1. BPM 泳道仅在 BusinessProcess 图纸显示
        CanvasLanes = diagram.Kind == DiagramKind.BusinessProcess && diagram.BpmDiagramType == null
            ? doc.BpmLanes.Where(l => string.IsNullOrEmpty(l.Stereotype) && !diagram.NodeSymbols.Any(s => s.Kind == DiagramSymbolKind.BpmParticipant && s.ModelObjectId == l.Id))
                .Select(l => new CanvasLaneBand { LaneId = l.Id, Name = l.Name, X = l.X, Y = l.Y, Width = l.Width, Height = l.Height, AccentColor = l.AccentColor }).ToList()
            : [];

        // 2. PDM 物理表与外键投影（严格遵循当前图纸 DisplayPreferences）
        HashSet<string> fkChildCols = doc.ForeignKeys.SelectMany(f => f.ColumnPairs).Select(p => p.ChildColumnId).ToHashSet(StringComparer.Ordinal);
        List<CanvasTableNode> tableNodes = [];
        Dictionary<string, (TableSymbol Symbol, int Columns)> tableBounds = new();
        DiagramPoint? DisplayAnchor(string id, DiagramPoint? point) =>
            tableBounds.TryGetValue(id, out var table) ? table.Symbol.DisplayAnchor(point, table.Columns) : point?.Clone();
        foreach (TableSymbol sym in diagram.TableSymbols)
        {
            Table? table = doc.FindTable(sym.TableId);
            if (table is null)
            {
                continue;
            }

            tableBounds[sym.Id] = (sym, table.Columns.Count);
            tableNodes.Add(new CanvasTableNode
            {
                SymbolId = sym.Id,
                TableId = table.Id,
                DisplayName = prefs.DisplayCodeInsteadOfName ? table.Code : table.DisplayName,
                QualifiedCode = prefs.DisplayCodeInsteadOfName ? table.DisplayName : table.GetQualifiedCode(),
                X = sym.X,
                Y = sym.Y,
                Width = sym.Width,
                Height = sym.Height,
                AccentColor = sym.AccentColor ?? "#1677FF",
                IsSelected = string.Equals(sym.Id, SelectedSymbolId, StringComparison.Ordinal) || (string.IsNullOrWhiteSpace(SelectedSymbolId) && string.Equals(table.Id, SelectedTableId, StringComparison.Ordinal)),
                Columns = table.Columns.Select(col => new CanvasColumnRow
                {
                    ColumnId = col.Id,
                    Code = prefs.DisplayCodeInsteadOfName ? col.Code : col.DisplayName,
                    DisplayName = col.DisplayName,
                    TypeSummary = prefs.ShowDataTypes ? FormatShortLogicalType(col, CurrentDocument.TargetDialect) : string.Empty,
                    IsPrimaryKey = prefs.ShowKeys && table.IsPrimaryKeyColumn(col.Id),
                    IsForeignKey = prefs.ShowKeys && fkChildCols.Contains(col.Id),
                    IsNotNull = prefs.ShowNullability && !col.IsNullable
                }).ToList()
            });
        }

        var parallelLanes = ErRelationshipPath.ParallelLanes(diagram);
        List<CanvasForeignKeyEdge> fkEdges = [];
        foreach (ForeignKeySymbol fkSym in diagram.ForeignKeySymbols)
        {
            ForeignKey? fk = doc.FindForeignKey(fkSym.ForeignKeyId);
            if (fk is null)
            {
                continue;
            }

            fkEdges.Add(new CanvasForeignKeyEdge
            {
                SymbolId = fkSym.Id,
                ForeignKeyId = fk.Id,
                SourceSymbolId = fkSym.SourceTableSymbolId,
                ErEndpoints = ErCardinality.Resolve(doc, diagram, fkSym),
                ParallelLane = parallelLanes.GetValueOrDefault(fkSym.Id),
                TargetSymbolId = fkSym.TargetTableSymbolId,
                BendPoints = fkSym.BendPoints.Select(p => p.Clone()).ToList(),
                SourceAnchor = DisplayAnchor(fkSym.SourceTableSymbolId, fkSym.SourceAnchor),
                TargetAnchor = DisplayAnchor(fkSym.TargetTableSymbolId, fkSym.TargetAnchor),
                Label = fkSym.ShowLabel ? fk.ConstraintName : string.Empty,
                IsComposite = fk.ColumnPairs.Count > 1,
                IsSelected = fk.Id == SelectedForeignKeyId && (_selectedEdgeSymbolId == null || fkSym.Id == _selectedEdgeSymbolId)
            });
        }

        // 3. 通用多模型节点与连线投影（CDM / LDM / View / BPM / OOM / PRJ）
        List<CanvasShapeNode> shapeNodes = [];
        Dictionary<string, DiagramSymbolKind> nodeKinds = new(StringComparer.Ordinal);
        foreach (DiagramNodeSymbol sym in diagram.NodeSymbols)
        {
            nodeKinds[sym.Id] = sym.Kind;
            CanvasShapeNode? projected = ProjectGenericNode(doc, sym);
            if (projected is not null)
            {
                projected.IsSelected = string.Equals(sym.Id, SelectedSymbolId, StringComparison.Ordinal);
                shapeNodes.Add(projected);
            }
        }

        List<CanvasGenericEdge> genericEdges = diagram.EdgeSymbols.Select(e =>
        {
            var endpoints = ErCardinality.Resolve(doc, diagram, e);
            return new CanvasGenericEdge
            {
                SymbolId = e.Id,
                ModelRelationId = e.ModelRelationId,
                SourceSymbolId = e.SourceNodeSymbolId,
                TargetSymbolId = e.TargetNodeSymbolId,
                StyleKind = e.StyleKind,
                SequenceMessageDashed = e.SequenceMessageDashed,
                Label = e.Label,
                ErEndpoints = endpoints,
                UsesErRouting = endpoints.HasValue || ErRelationshipPath.IsErInheritance(diagram, e),
                SourceIsInheritanceHub = nodeKinds.GetValueOrDefault(e.SourceNodeSymbolId) == DiagramSymbolKind.InheritanceHub,
                TargetIsInheritanceHub = nodeKinds.GetValueOrDefault(e.TargetNodeSymbolId) == DiagramSymbolKind.InheritanceHub,
                ParallelLane = parallelLanes.GetValueOrDefault(e.Id),
                SourceCardinality = endpoints.HasValue ? ModelRelationEditor.Cardinality(endpoints.Value.Source) : e.SourceCardinality,
                TargetCardinality = endpoints.HasValue ? ModelRelationEditor.Cardinality(endpoints.Value.Target) : e.TargetCardinality,
                BendPoints = e.BendPoints.Select(p => p.Clone()).ToArray(),
                SourceAnchor = e.SourceAnchor?.Clone(),
                TargetAnchor = e.TargetAnchor?.Clone(),
                IsSelected = _selectedEdgeSymbolId is not null ? e.Id == _selectedEdgeSymbolId
                    : SelectedForeignKeyId is not null && e.ModelRelationId == SelectedForeignKeyId
            };
        }).ToList();

        CanvasNodes = tableNodes;
        CanvasEdges = fkEdges;
        CanvasShapeNodes = shapeNodes;
        CanvasSequenceFrames = diagram.SequenceFrames;
        CanvasGenericEdges = genericEdges;
        CanvasAnnotations = diagram.Annotations.Select(a => new CanvasAnnotationItem
        {
            AnnotationId = a.Id,
            Kind = a.Kind,
            Title = a.Title,
            Text = a.Text,
            X = a.X,
            Y = a.Y,
            Width = a.Width,
            Height = a.Height,
            FillColor = a.FillColor ?? "#FFFBE6",
            StrokeColor = a.StrokeColor ?? "#FAAD14",
            IsSelected = string.Equals(a.Id, SelectedAnnotationId, StringComparison.Ordinal) || string.Equals(a.Id, SelectedSymbolId, StringComparison.Ordinal)
        }).ToList();
        CanvasNoteLinks = diagram.NoteLinks.Select(l => new CanvasNoteLinkItem
        {
            LinkId = l.Id,
            IsSelected = l.Id == _selectedNoteLinkId,
            SourceId = l.SourceId,
            TargetId = l.TargetId,
            Label = l.Label
        }).ToList();
    }

    private static CanvasShapeNode? ProjectGenericNode(ModelDocument doc, DiagramNodeSymbol sym)
    {
        switch (sym.Kind)
        {
            case DiagramSymbolKind.DatabaseView:
                DatabaseView? view = doc.Views.FirstOrDefault(v => string.Equals(v.Id, sym.ModelObjectId, StringComparison.Ordinal));
                if (view is null)
                {
                    return null;
                }

                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = view.Id,
                    Kind = sym.Kind,
                    Stereotype = "«VIEW»",
                    Title = view.DisplayName,
                    Subtitle = view.GetQualifiedCode(),
                    SectionOneLines = [view.SqlQuery.Length > 48 ? view.SqlQuery[..48] + "..." : view.SqlQuery],
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#13C2C2"
                };

            case DiagramSymbolKind.ConceptualEntity:
                ConceptualEntity? cdm = doc.FindConceptualEntity(sym.ModelObjectId);
                if (cdm is null)
                {
                    return null;
                }

                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = cdm.Id,
                    Kind = sym.Kind,
                    Stereotype = "«CDM»",
                    Title = cdm.DisplayName,
                    Subtitle = cdm.Code,
                    EntityAttributeRows = cdm.Attributes.Select(a =>
                    {
                        DataItem? di = doc.FindDataItem(a.DataItemId);
                        string type = di == null ? "" : FormatEntityAttributeType(di.LogicalType,
                            di.RawDataType, di.Length, di.Precision, di.Scale);
                        return new CanvasEntityAttributeRow(di?.DisplayName ?? "(缺失数据项)", di?.Code ?? "",
                            type, a.IsPrimaryIdentifier, a.IsMandatory) { AttributeId = a.Id };
                    }).ToArray(),
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#08979C"
                };

            case DiagramSymbolKind.InheritanceHub:
                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = sym.ModelObjectId,
                    Kind = sym.Kind,
                    Title = "ISA",
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#FA8C16"
                };

            case DiagramSymbolKind.LogicalEntity:
                LogicalEntity? ldm = doc.FindLogicalEntity(sym.ModelObjectId);
                if (ldm is null)
                {
                    return null;
                }

                LogicalIdentifier? ldmPk = ldm.GetPrimaryIdentifier();
                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = ldm.Id,
                    Kind = sym.Kind,
                    Stereotype = "«LDM»",
                    Title = ldm.DisplayName,
                    Subtitle = ldm.Code,
                    EntityAttributeRows = ldm.Attributes.Select(a => new CanvasEntityAttributeRow(
                        a.DisplayName, a.Code, FormatEntityAttributeType(a.LogicalType, a.RawDataType, a.Length, a.Precision, a.Scale),
                        ldmPk?.AttributeIds.Contains(a.Id) == true, a.IsMandatory)).ToArray(),
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#722ED1"
                };

            case DiagramSymbolKind.BpmStart:
            case DiagramSymbolKind.BpmEnd:
            case DiagramSymbolKind.BpmProcess:
            case DiagramSymbolKind.BpmSubProcess:
            case DiagramSymbolKind.BpmDecision:
            case DiagramSymbolKind.BpmSynchronization:
            case DiagramSymbolKind.BpmResource:
            case DiagramSymbolKind.BpmVariable:
            case DiagramSymbolKind.BpmBoundaryEvent:
            case DiagramSymbolKind.BpmMessageFormat:
            case DiagramSymbolKind.BpmChoreographyTask:
            case DiagramSymbolKind.BpmConversationNode:
            case DiagramSymbolKind.BpmProcessShortcut:
            case DiagramSymbolKind.BpmFileObject:
            case DiagramSymbolKind.BpmExtendedObject:
                BpmNode? bpm = doc.FindBpmNode(sym.ModelObjectId);
                if (bpm is null)
                {
                    return null;
                }

                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = bpm.Id,
                    Kind = sym.Kind,
                    Title = bpm.Name,
                    Stereotype = bpm.Stereotype ?? "",
                    Subtitle = string.IsNullOrWhiteSpace(bpm.Performer) ? bpm.Code : bpm.Performer,
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#1677FF"
                };

            case DiagramSymbolKind.BpmParticipant:
            case DiagramSymbolKind.BpmLaneGroup:
                var participant = doc.BpmLanes.FirstOrDefault(l => l.Id == sym.ModelObjectId);
                return new CanvasShapeNode
                {
                    SymbolId = sym.Id, ModelObjectId = sym.ModelObjectId, Kind = sym.Kind,
                    Title = participant?.Name ?? "", Stereotype = participant?.Stereotype ?? "",
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height,
                    AccentColor = sym.AccentColor ?? "#5B7382"
                };

            case DiagramSymbolKind.UmlClassifier:
                OomClassifier? cls = doc.FindOomClassifier(sym.ModelObjectId);
                if (cls is null)
                {
                    return null;
                }

                string stereo = cls.Kind switch
                {
                    OomClassifierKind.Interface => "«interface»",
                    OomClassifierKind.AbstractClass => "«abstract»",
                    OomClassifierKind.Enum => "«enumeration»",
                    _ => string.Empty
                };
                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = cls.Id,
                    Kind = sym.Kind,
                    Stereotype = stereo,
                    Title = cls.Name,
                    Subtitle = cls.Namespace,
                    SectionOneLines = cls.Attributes.Select(a => $"{FormatUmlVis(a.Visibility)} {a.Name} : {a.DataType}").ToList(),
                    SectionTwoLines = cls.Operations.Select(o => $"{FormatUmlVis(o.Visibility)} {o.Name}({o.ParametersSignature}) : {o.ReturnType}").ToList(),
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#2F54EB"
                };

            case DiagramSymbolKind.ProjectDocument:
                ProjectDocumentItem? pdoc = doc.ProjectDocuments.FirstOrDefault(p => string.Equals(p.Id, sym.ModelObjectId, StringComparison.Ordinal));
                if (pdoc is null)
                {
                    return null;
                }

                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = pdoc.Id,
                    Kind = sym.Kind,
                    Stereotype = $"«{pdoc.Kind}»",
                    Title = pdoc.Name,
                    Subtitle = pdoc.Location,
                    SectionOneLines = [$"路径: {pdoc.Location}"],
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#1677FF"
                };

            case DiagramSymbolKind.UmlActor:
            case DiagramSymbolKind.UmlUseCase:
            case DiagramSymbolKind.UmlLifeline:
            case DiagramSymbolKind.UmlState:
            case DiagramSymbolKind.UmlInitialState:
            case DiagramSymbolKind.UmlFinalState:
            case DiagramSymbolKind.UmlActivityAction:
            case DiagramSymbolKind.UmlComponent:
            case DiagramSymbolKind.UmlNode:
                OomClassifier? beh = doc.FindOomClassifier(sym.ModelObjectId);
                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = sym.ModelObjectId,
                    Kind = sym.Kind,
                    Title = sym.Kind is DiagramSymbolKind.UmlActor or DiagramSymbolKind.UmlUseCase && !string.IsNullOrWhiteSpace(beh?.DisplayName)
                        ? beh.DisplayName : beh?.Name ?? sym.Kind.ToString(),
                    Subtitle = beh?.Comment ?? string.Empty,
                    SequenceLifelineEndOffset = sym.SequenceLifelineEndOffset,
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#2F54EB"
                };

            case DiagramSymbolKind.DmmSource:
            case DiagramSymbolKind.DmmTransform:
            case DiagramSymbolKind.DmmTarget:
            case DiagramSymbolKind.DmmObject:
                DmmNode? dmm = doc.DmmNodes.FirstOrDefault(n => string.Equals(n.Id, sym.ModelObjectId, StringComparison.Ordinal));
                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = sym.ModelObjectId,
                    Kind = sym.Kind,
                    Title = dmm?.Name ?? sym.Kind.ToString(),
                    Subtitle = dmm?.NativeType ?? dmm?.TransformationRule ?? "ETL",
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#13C2C2"
                };

            case DiagramSymbolKind.XsmElement:
            case DiagramSymbolKind.XsmComplexType:
            case DiagramSymbolKind.XsmAttribute:
            case DiagramSymbolKind.XsmAttributeGroup:
            case DiagramSymbolKind.XsmSimpleType:
            case DiagramSymbolKind.XsmAny:
            case DiagramSymbolKind.XsmGroup:
            case DiagramSymbolKind.XsmGroupParticle:
                XsmItem? xsm = doc.XsmItems.FirstOrDefault(i => string.Equals(i.Id, sym.ModelObjectId, StringComparison.Ordinal));
                if (xsm is null)
                {
                    return null;
                }

                List<string> xsmChildren = doc.XsmItems
                    .Where(c => string.Equals(c.ParentId, xsm.Id, StringComparison.Ordinal))
                    .Select(c => c.Kind == XsmNodeKind.Attribute ? $"@{c.DisplayLabel} : {c.DataType}" : $"<{c.DisplayLabel}> : {c.DataType} [{c.MinOccurs}..{c.MaxOccurs}]")
                    .ToList();
                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = xsm.Id,
                    Kind = sym.Kind,
                    Stereotype = $"«{xsm.Kind}»",
                    Title = xsm.DisplayLabel,
                    Subtitle = xsm.DataType,
                    SectionOneLines = xsmChildren.Count > 0 ? xsmChildren : [xsm.Comment],
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#722ED1"
                };

            case DiagramSymbolKind.EamNode:
                EamNode? eam = doc.EamNodes.FirstOrDefault(n => string.Equals(n.Id, sym.ModelObjectId, StringComparison.Ordinal));
                if (eam is null)
                {
                    var linked = doc.FindDiagram(sym.ModelObjectId);
                    return linked == null ? null : new CanvasShapeNode
                    {
                        SymbolId = sym.Id, ModelObjectId = linked.Id, Kind = sym.Kind, Title = linked.Name, Subtitle = "图纸",
                        X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#1677FF"
                    };
                }

                return new CanvasShapeNode
                {
                    SymbolId = sym.Id,
                    ModelObjectId = eam.Id,
                    Kind = sym.Kind,
                    Stereotype = $"«{eam.NativeType ?? eam.Layer.ToString()}»",
                    Title = eam.Name,
                    Subtitle = eam.Code,
                    SectionOneLines = [string.IsNullOrWhiteSpace(eam.Description) ? "企业架构组件" : eam.Description],
                    X = sym.X, Y = sym.Y, Width = sym.Width, Height = sym.Height, AccentColor = sym.AccentColor ?? "#1677FF"
                };

            default:
                return null;
        }
    }

    private void RefreshActiveInspector()
    {
        if (HasSelectedTable && !string.IsNullOrWhiteSpace(SelectedTableId))
        {
            LoadSelectedTableIntoInspector();
        }
        else if (HasSelectedCdmEntity && !string.IsNullOrWhiteSpace(SelectedCdmEntityId))
        {
            LoadSelectedCdmEntityIntoInspector();
        }
        else if (HasSelectedBpmNode && !string.IsNullOrWhiteSpace(SelectedBpmNodeId))
        {
            LoadSelectedBpmNodeIntoInspector();
        }
        else if (HasSelectedOomClassifier && !string.IsNullOrWhiteSpace(SelectedOomClassifierId))
        {
            LoadSelectedOomClassifierIntoInspector();
        }
        else if (HasSelectedAnnotation && !string.IsNullOrWhiteSpace(SelectedAnnotationId))
        {
            LoadSelectedAnnotationIntoInspector();
        }
    }

    private void FocusTable(string tableId)
    {
        SetInspectorMode("Table");
        SelectedTableId = tableId;
        SelectedForeignKeyId = null;
        PendingDeletionImpact = null;
        Diagram? active = string.IsNullOrWhiteSpace(ActiveDiagramId) ? null : _session.Document.FindDiagram(ActiveDiagramId);
        SelectedSymbolId = active?.TableSymbols.FirstOrDefault(s => string.Equals(s.TableId, tableId, StringComparison.Ordinal))?.Id;
        LoadSelectedTableIntoInspector();
        Table? t = _session.Document.FindTable(tableId);
        RefreshImpactAnalysis(tableId, t is null ? tableId : $"PDM 表 {t.DisplayName} ({t.GetQualifiedCode()})");
        RefreshCanvasProjection();
    }

    private void FocusCdmEntity(string entityId)
    {
        SetInspectorMode("CdmEntity");
        SelectedCdmEntityId = entityId;
        Diagram? active = string.IsNullOrWhiteSpace(ActiveDiagramId) ? null : _session.Document.FindDiagram(ActiveDiagramId);
        SelectedSymbolId = active?.NodeSymbols.FirstOrDefault(s => string.Equals(s.ModelObjectId, entityId, StringComparison.Ordinal))?.Id;
        LoadSelectedCdmEntityIntoInspector();
        ConceptualEntity? e = _session.Document.FindConceptualEntity(entityId);
        RefreshImpactAnalysis(entityId, e is null ? entityId : $"CDM 概念实体 {e.DisplayName} ({e.Code})");
        RefreshCanvasProjection();
    }

    private void FocusBpmNode(string nodeId)
    {
        SetInspectorMode("BpmNode");
        SelectedBpmNodeId = nodeId;
        Diagram? active = string.IsNullOrWhiteSpace(ActiveDiagramId) ? null : _session.Document.FindDiagram(ActiveDiagramId);
        SelectedSymbolId = active?.NodeSymbols.FirstOrDefault(s => string.Equals(s.ModelObjectId, nodeId, StringComparison.Ordinal))?.Id;
        LoadSelectedBpmNodeIntoInspector();
        BpmNode? n = _session.Document.FindBpmNode(nodeId);
        RefreshImpactAnalysis(nodeId, n is null ? nodeId : $"BPM 流程节点 {n.Name} ({n.Kind})");
        RefreshCanvasProjection();
    }

    private void FocusOomClassifier(string classifierId)
    {
        SetInspectorMode("OomClassifier");
        SelectedOomClassifierId = classifierId;
        Diagram? active = string.IsNullOrWhiteSpace(ActiveDiagramId) ? null : _session.Document.FindDiagram(ActiveDiagramId);
        SelectedSymbolId = active?.NodeSymbols.FirstOrDefault(s => string.Equals(s.ModelObjectId, classifierId, StringComparison.Ordinal))?.Id;
        LoadSelectedOomClassifierIntoInspector();
        OomClassifier? c = _session.Document.FindOomClassifier(classifierId);
        RefreshImpactAnalysis(classifierId, c is null ? classifierId : $"OOM {c.Kind} {c.Name}");
        RefreshCanvasProjection();
    }

    // 同一个继承关系的不同分支共享模型标识，但有独立的图符标识。
    private string? _selectedEdgeSymbolId;
    private string? _selectedNoteLinkId;

    private void ClearInspectorSelection()
    {
        SetInspectorMode("None");
        SelectedSymbolId = null;
        SelectedTableId = null;
        SelectedCdmEntityId = null;
        SelectedBpmNodeId = null;
        SelectedOomClassifierId = null;
        SelectedAnnotationId = null;
    }

    private void SetInspectorMode(string mode)
    {
        SelectedForeignKeyId = _selectedEdgeSymbolId = _selectedNoteLinkId = null;
        InspectorMode = mode;
        HasSelectedTable = mode == "Table";
        HasSelectedCdmEntity = mode == "CdmEntity";
        HasSelectedBpmNode = mode == "BpmNode";
        HasSelectedOomClassifier = mode == "OomClassifier";
        HasSelectedAnnotation = mode == "Annotation";
        OnPropertyChanged(nameof(HasNoSelection));
    }

    /// <summary>聚焦并载入图纸中的自由符号或批注对象到属性面板。</summary>
    /// <param name="annotationId">批注稳定标识。</param>
    private void FocusAnnotation(string annotationId)
    {
        SetInspectorMode("Annotation");
        SelectedAnnotationId = annotationId;
        SelectedSymbolId = annotationId;
        LoadSelectedAnnotationIntoInspector();
        RefreshCanvasProjection();
    }

    /// <summary>将当前选中自由符号或批注字段加载到属性编辑区。</summary>
    private void LoadSelectedAnnotationIntoInspector()
    {
        Diagram? diag = string.IsNullOrWhiteSpace(ActiveDiagramId) ? null : _session.Document.FindDiagram(ActiveDiagramId);
        DiagramAnnotation? ann = diag?.Annotations.FirstOrDefault(a => string.Equals(a.Id, SelectedAnnotationId, StringComparison.Ordinal));
        if (ann is null)
        {
            ClearInspectorSelection();
            return;
        }

        EditAnnotationTitle = ann.Title;
        EditAnnotationText = ann.Text;
        EditAnnotationFillColor = ann.FillColor ?? "#FFFBE6";
        EditAnnotationStrokeColor = ann.StrokeColor ?? "#FAAD14";
    }

    /// <summary>按当前图纸类型重建右侧 工具箱分组清单。</summary>
    private void RebuildToolbox()
    {
        ToolboxGroups.Clear();
        foreach (ToolboxGroupViewModel group in ToolboxCatalogBuilder.BuildForDiagram(ActiveDiagramKind, ActiveTool))
        {
            ToolboxGroups.Add(group);
        }
    }

    /// <summary>同步工具箱内全部按钮的高亮激活状态。</summary>
    private void SyncToolboxActiveHighlight()
    {
        foreach (ToolboxGroupViewModel group in ToolboxGroups)
        {
            foreach (ToolboxItemViewModel item in group.Items)
            {
                item.IsActive = item.ToolMode == ActiveTool;
            }
        }
    }

    /// <summary>在指定世界坐标处放置 BPM 流程节点并自动匹配所属泳道。</summary>
    /// <param name="kind">流程节点种类。</param>
    /// <param name="name">节点名称。</param>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="x">横坐标。</param>
    /// <param name="y">纵坐标。</param>
    private void PlaceBpmNodeAt(BpmNodeKind kind, string name, string diagramId, double x, double y)
    {
        var lanes = _session.Document.BpmLanes.Where(l => l.Stereotype is not ("Participant" or "Pool"));
        BpmLane? matchedLane = lanes.FirstOrDefault(l => y >= l.Y && y <= l.Y + l.Height) ?? lanes.FirstOrDefault();
        string nodeId = _session.AddBpmNode(name, kind, matchedLane?.Id, diagramId, x, y);
        FocusBpmNode(nodeId);
        StatusMessage = $"已在 ({x:0}, {y:0}) 放置 BPM {kind} 节点“{name}”。";
    }

    /// <summary>在指定世界坐标处放置 UML 分类器框图。</summary>
    /// <param name="kind">分类器种类。</param>
    /// <param name="baseName">默认前缀名。</param>
    /// <param name="diagramId">目标图纸标识。</param>
    /// <param name="x">横坐标。</param>
    /// <param name="y">纵坐标。</param>
    private void PlaceOomAt(OomClassifierKind kind, string baseName, string diagramId, double x, double y)
    {
        int seq = _session.Document.OomClassifiers.Count + 1;
        string name = $"{baseName}{seq}";
        string id = _session.AddOomClassifier(name, $"{kind}_{seq}", kind, "Enterprise.Domain", diagramId, x, y);
        FocusOomClassifier(id);
        StatusMessage = $"已在 ({x:0}, {y:0}) 放置 UML {kind} “{name}”。";
    }

    /// <summary>构建左侧 层级对象浏览器树（工作区 → 模型 → 图纸/物理表→列·键·索引/CDM/LDM/BPM/OOM/XSM/EAM/RQM）。</summary>
    private void RefreshBrowserTree()
    {
        ModelDocument doc = _session.Document;
        // 完整树只在模型变化时重建。输入搜索词不修改节点或展开状态。
        const string kw = "";
        var priorExpansion = BrowserTreeRoots.SelectMany(r => r.DescendantsAndSelf()).ToLookup(n => n.StateKey, n => n.IsExpanded);
        var localSelection = SelectedBrowserTreeNode;
        BrowserTreeRoots.Clear();

        var modelRoot = BuildBrowserModelRoot(doc, kw);
        foreach (var node in modelRoot.DescendantsAndSelf())
        {
            if (priorExpansion.Contains(node.StateKey))
                node.IsExpanded = priorExpansion[node.StateKey].First();
        }
        BrowserTreeRoots.Add(modelRoot);
        if (Workspace.Documents.Contains(this))
            Workspace.ActiveDocument?.RefreshWorkspaceExplorer();
        if (localSelection is { Owner: null } && localSelection.Category is not ("WorkspaceRoot" or "WorkspaceFolder"))
            SelectedBrowserTreeNode = modelRoot.DescendantsAndSelf().FirstOrDefault(n => n.StateKey == localSelection.StateKey);
    }

    /// <summary>依据指定模型与当前搜索词建立独立的对象节点，供文档树与跨文档工作区使用。</summary>
    /// <param name="doc">提供实体、成员与关系的模型。</param>
    /// <param name="kw">当前视图的搜索词，空字符串显示所有对象。</param>
    private static BrowserTreeNodeViewModel BuildBrowserModelRoot(ModelDocument doc, string kw)
    {
        string modelDetails = doc.Kind == ModelKind.Physical ? $"{doc.TargetDialect} {doc.TargetDialectVersion}" : "";
        BrowserTreeNodeViewModel modelRoot = new("Model", doc.Id, doc.DisplayName, modelDetails, "WS", "#1677FF", isExpanded: true);
        var packages = new PhysicalPackageIndex(doc);
        var packageBrowser = new PhysicalPackageBrowser(packages, modelRoot, kw);

        // 1. 图纸文件夹
        BrowserTreeNodeViewModel diagramsFolder = new("Folder", string.Empty, $"可视化图纸 ({doc.Diagrams.Count})", string.Empty, "DIAG", "#1677FF", isExpanded: true);
        foreach (Diagram diag in doc.Diagrams)
        {
            var owner = diag.Kind == DiagramKind.PhysicalEr ? packages.Resolve(diag.PackageId, diag.PackageName) : null;
            if (owner is not null)
            {
                if (MatchesKeyword(kw, diag.Name, diag.Kind.ToString()) || packageBrowser.MatchesPackage(owner.Id))
                    packageBrowser.Scope(owner.Id).Children.Add(new("ModelDiagram", $"{doc.Id}|{diag.Id}", diag.Name, $"{diag.TotalNodeCount}", "图", "#254E7A")
                        { SearchAlias = diag.Kind.ToString() });
            }
            else if (MatchesKeyword(kw, diag.Name, diag.Kind.ToString()))
            {
                diagramsFolder.Children.Add(new BrowserTreeNodeViewModel("Diagram", diag.Id, diag.Name, $"{diag.TotalNodeCount} 图元", diag.Kind.ToString()[..3].ToUpperInvariant(), "#1677FF"));
            }
        }

        if (diagramsFolder.Children.Count > 0) modelRoot.Children.Add(diagramsFolder);

        // 2. PDM 物理表（按 Package 包路径分组呈现在对象树中，包含列、键、索引与检查约束）
        foreach (Table table in doc.Tables)
        {
            var owner = packages.Resolve(table.PackageId, table.PackageName);
            bool tableMatches = MatchesKeyword(kw, table.DisplayName, table.Code, table.Schema) || packageBrowser.MatchesPackage(owner?.Id);
            if (!tableMatches && !table.Columns.Any(c => MatchesKeyword(kw, c.DisplayName, c.Code))) continue;

            BrowserTreeNodeViewModel tblNode = new("Table", table.Id, $"{table.DisplayName} ({table.Code})", $"{table.Columns.Count} 列", "TBL", "#1677FF", isExpanded: !string.IsNullOrWhiteSpace(kw))
                { SearchAlias = table.Schema };
            foreach (Column col in table.Columns)
            {
                if (!tableMatches && !MatchesKeyword(kw, col.DisplayName, col.Code)) continue;
                bool isPk = table.IsPrimaryKeyColumn(col.Id);
                tblNode.Children.Add(new BrowserTreeNodeViewModel("Column", $"{table.Id}|{col.Id}", col.Code, FormatShortLogicalType(col, doc.TargetDialect), isPk ? "PK" : "COL", isPk ? "#FAAD14" : "#64748B")
                    { SearchAlias = col.DisplayName });
            }

            foreach (TableKey key in table.Keys)
            {
                tblNode.Children.Add(new BrowserTreeNodeViewModel("Key", $"{table.Id}|{key.Id}", key.Name, key.IsPrimary ? "主键约束" : "唯一约束", key.IsPrimary ? "PK" : "UQ", "#FA8C16"));
            }

            foreach (TableIndex idx in table.Indexes)
            {
                tblNode.Children.Add(new BrowserTreeNodeViewModel("Index", $"{table.Id}|{idx.Id}", idx.Name, idx.IsUnique ? "唯一索引" : "普通索引", "IDX", "#722ED1"));
            }

            foreach (CheckConstraint ck in table.CheckConstraints)
            {
                tblNode.Children.Add(new BrowserTreeNodeViewModel("Table", table.Id, ck.Name, ck.Expression, "CHK", "#13C2C2"));
            }

            packageBrowser.AddMember(owner?.Id, "PDM", tblNode);
        }

        foreach (var domain in doc.Domains)
            if (MatchesKeyword(kw, domain.DisplayName, domain.Code) || packageBrowser.MatchesPackage(domain.PackageId))
                packageBrowser.AddMember(domain.PackageId, "DOM", new("Domain", domain.Id, domain.DisplayName, domain.Code, "DOM", "#0891B2"));

        // 2.5 物理数据库序列
        if (doc.Sequences.Count > 0)
        {
            BrowserTreeNodeViewModel seqFolder = new("Folder", string.Empty, $"数据库序列 ({doc.Sequences.Count})", string.Empty, "SEQ", "#13C2C2");
            foreach (DatabaseSequence seq in doc.Sequences)
            {
                if (MatchesKeyword(kw, seq.Name, seq.Schema))
                {
                    seqFolder.Children.Add(new BrowserTreeNodeViewModel("Sequence", seq.Id, seq.Name, $"Start={seq.StartWith}", "SEQ", "#13C2C2")
                        { SearchAlias = seq.Schema });
                }
            }

            if (seqFolder.Children.Count > 0) modelRoot.Children.Add(seqFolder);
        }

        // 3. 外键约束
        foreach (ForeignKey fk in doc.ForeignKeys.OrderBy(f => f.ConstraintName, StringComparer.CurrentCultureIgnoreCase))
        {
            if (MatchesKeyword(kw, fk.ConstraintName, fk.DisplayName) || packageBrowser.MatchesPackage(fk.PackageId))
            {
                packageBrowser.AddMember(fk.PackageId, "FK", new("ForeignKey", fk.Id, fk.ConstraintName, fk.DisplayName, "FK", "#52C41A")
                    { CanDeleteRelation = true });
            }
        }

        packageBrowser.Complete();

        // 4. CDM 概念实体
        BrowserTreeNodeViewModel cdmFolder = new("Folder", string.Empty, $"CDM 概念实体 ({doc.ConceptualEntities.Count})", string.Empty, "CDM", "#08979C");
        var dataItems = doc.DataItems.ToLookup(item => item.Id, StringComparer.Ordinal);
        foreach (ConceptualEntity ent in doc.ConceptualEntities)
        {
            var parent = new BrowserTreeNodeViewModel("CdmEntity", ent.Id, $"{ent.DisplayName} ({ent.Code})", $"{ent.Attributes.Count} 属性", "CDM", "#08979C");
            bool matches = MatchesKeyword(kw, ent.DisplayName, ent.Code);
            foreach (var attribute in ent.Attributes)
            {
                var item = dataItems[attribute.DataItemId].FirstOrDefault();
                if (!matches && !MatchesKeyword(kw, item?.DisplayName, item?.Code)) continue;
                parent.Children.Add(new("CdmAttribute", $"{ent.Id}|{attribute.Id}", item == null ? "缺少数据项" : $"{item.DisplayName} ({item.Code})",
                    attribute.IsPrimaryIdentifier ? "主标识" : attribute.IsMandatory ? "必填" : "可选", "A", "#08979C"));
            }
            if (matches || parent.Children.Count > 0) cdmFolder.Children.Add(parent);
        }

        if (cdmFolder.Children.Count > 0) modelRoot.Children.Add(cdmFolder);

        // 5. LDM 逻辑实体
        BrowserTreeNodeViewModel ldmFolder = new("Folder", string.Empty, $"LDM 逻辑实体 ({doc.LogicalEntities.Count})", string.Empty, "LDM", "#722ED1");
        foreach (LogicalEntity ent in doc.LogicalEntities)
        {
            var parent = new BrowserTreeNodeViewModel("LogicalEntity", ent.Id, $"{ent.DisplayName} ({ent.Code})", $"{ent.Attributes.Count} 属性", "LDM", "#722ED1");
            bool matches = MatchesKeyword(kw, ent.DisplayName, ent.Code);
            foreach (var attribute in ent.Attributes.Where(a => matches || MatchesKeyword(kw, a.DisplayName, a.Code)))
                parent.Children.Add(new("LogicalAttribute", $"{ent.Id}|{attribute.Id}", $"{attribute.DisplayName} ({attribute.Code})", attribute.IsMandatory ? "必填" : "可选", "A", "#722ED1"));
            foreach (var identifier in ent.Identifiers.Where(i => matches || MatchesKeyword(kw, i.Name)))
                parent.Children.Add(new("LogicalIdentifier", $"{ent.Id}|{identifier.Id}", identifier.Name, identifier.IsPrimary ? "主标识" : "备用标识", "ID", "#722ED1"));
            if (matches || parent.Children.Count > 0) ldmFolder.Children.Add(parent);
        }

        if (ldmFolder.Children.Count > 0) modelRoot.Children.Add(ldmFolder);

        // 6. BPM 业务流程节点
        BrowserTreeNodeViewModel bpmFolder = new("Folder", string.Empty, $"BPM 业务流程 ({doc.BpmNodes.Count})", string.Empty, "BPM", "#FA8C16");
        foreach (BpmNode node in doc.BpmNodes)
        {
            if (MatchesKeyword(kw, node.Name, node.Code, node.Performer))
            {
                bpmFolder.Children.Add(new BrowserTreeNodeViewModel("BpmNode", node.Id, node.Name, node.Kind.ToString(), "BPM", "#FA8C16")
                    { SearchAlias = $"{node.Code}\n{node.Performer}" });
            }
        }

        foreach (var participant in doc.BpmLanes.Where(p => MatchesKeyword(kw, p.Name, p.Code)))
            bpmFolder.Children.Add(new("BpmParticipant", participant.Id, participant.Name, participant.Code, "ORG", "#FA8C16"));
        if (bpmFolder.Children.Count > 0) modelRoot.Children.Add(bpmFolder);

        // 7. OOM UML 类/接口/枚举
        BrowserTreeNodeViewModel oomFolder = new("Folder", string.Empty, $"OOM 面向对象 ({doc.OomClassifiers.Count})", string.Empty, "UML", "#2F54EB");
        foreach (OomClassifier cls in doc.OomClassifiers)
        {
            var parent = new BrowserTreeNodeViewModel("OomClassifier", cls.Id, cls.Name, cls.Kind.ToString(), "UML", "#2F54EB")
                { SearchAlias = $"{cls.DisplayName}\n{cls.Namespace}" };
            bool matches = MatchesKeyword(kw, cls.Name, cls.DisplayName, cls.Namespace);
            foreach (var field in cls.Attributes.Where(a => matches || MatchesKeyword(kw, a.Name, a.DataType)))
                parent.Children.Add(new("OomAttribute", $"{cls.Id}|{field.Id}", field.Name, field.DataType, "A", "#2F54EB"));
            foreach (var operation in cls.Operations.Where(o => matches || MatchesKeyword(kw, o.Name, o.ReturnType)))
                parent.Children.Add(new("OomOperation", $"{cls.Id}|{operation.Id}", operation.Name, operation.ReturnType, "OP", "#2F54EB"));
            if (matches || parent.Children.Count > 0) oomFolder.Children.Add(parent);
        }

        if (oomFolder.Children.Count > 0) modelRoot.Children.Add(oomFolder);

        // 8. XSM / EAM / RQM 扩展模型文件夹
        if (doc.XsmItems.Count > 0)
        {
            BrowserTreeNodeViewModel xsmFolder = new("Folder", string.Empty, $"XSM XML 模式 ({doc.XsmItems.Count})", string.Empty, "XSM", "#722ED1");
            foreach (XsmItem item in doc.XsmItems)
            {
                if (MatchesKeyword(kw, item.Name, item.DataType))
                {
                    xsmFolder.Children.Add(new BrowserTreeNodeViewModel("XsmItem", item.Id, item.Name, item.DataType, "XSD", "#722ED1"));
                }
            }

            if (xsmFolder.Children.Count > 0) modelRoot.Children.Add(xsmFolder);
        }

        if (doc.EamNodes.Count > 0)
        {
            BrowserTreeNodeViewModel eamFolder = new("Folder", string.Empty, $"EAM 企业架构 ({doc.EamNodes.Count})", string.Empty, "EAM", "#13C2C2");
            foreach (EamNode node in doc.EamNodes)
            {
                if (MatchesKeyword(kw, node.Name, node.Code, node.Layer.ToString()))
                {
                    eamFolder.Children.Add(new BrowserTreeNodeViewModel("EamNode", node.Id, node.Name, node.Layer.ToString(), "EAM", "#13C2C2")
                        { SearchAlias = node.Code });
                }
            }

            if (eamFolder.Children.Count > 0) modelRoot.Children.Add(eamFolder);
        }

        if (doc.Requirements.Count > 0)
        {
            BrowserTreeNodeViewModel rqmFolder = new("Folder", string.Empty, $"RQM 需求矩阵 ({doc.Requirements.Count})", string.Empty, "RQM", "#EB2F96");
            foreach (RequirementItem req in doc.Requirements)
            {
                if (MatchesKeyword(kw, req.Code, req.Title, req.Owner))
                {
                    rqmFolder.Children.Add(new BrowserTreeNodeViewModel("Requirement", req.Id, $"{req.Code} {req.Title}", req.Status, "REQ", "#EB2F96")
                        { SearchAlias = req.Owner });
                }
            }

            if (rqmFolder.Children.Count > 0) modelRoot.Children.Add(rqmFolder);
        }

        void AddModelFolder(string title, string badge, IEnumerable<BrowserTreeNodeViewModel> nodes)
        {
            var folder = new BrowserTreeNodeViewModel("Folder", "", title, "", badge);
            foreach (var node in nodes.Where(n => MatchesKeyword(kw, n.Title, n.Subtitle))) folder.Children.Add(node);
            if (folder.Children.Count > 0) modelRoot.Children.Add(folder);
        }
        AddModelFolder("数据库视图", "VIEW", doc.Views.Select(v => new BrowserTreeNodeViewModel("DatabaseView", v.Id, v.DisplayName, $"{v.Schema}.{v.Code}", "VIEW")));
        AddModelFolder("存储过程", "PROC", doc.StoredProcedures.Select(p =>
            new BrowserTreeNodeViewModel("StoredProcedure", p.Id, p.NativeDisplayName ?? p.Name, p.Name, "PROC")));
        AddModelFolder("DMM 数据移动", "DMM", doc.DmmNodes.Select(n => new BrowserTreeNodeViewModel("DmmNode", n.Id, n.Name, n.NodeKind, "DMM")));
        AddProjectMembers(modelRoot, doc, kw);
        BrowserTreeNodeViewModel Relation(string id, string name, string type) => new("ModelRelation", id, name, type, "REL");
        var drawn = doc.Diagrams.Where(d => d.Kind == DiagramKind.ConceptualEr)
            .SelectMany(d => d.EdgeSymbols).Select(e => e.ModelRelationId).ToHashSet();
        AddModelFolder("模型关系", "REL", doc.ConceptualRelationships.Select(r =>
            new BrowserTreeNodeViewModel("ModelRelation", r.Id, r.DisplayName, drawn.Contains(r.Id) ? "CDM 关系" : "未上图", "REL")
            { SearchAlias = r.Code, IsUndrawnRelationship = !drawn.Contains(r.Id), CanDeleteRelation = true })
            .Concat(doc.ConceptualInheritances.Select(r => Relation(r.Id, r.Name, "CDM 继承")))
            .Concat(doc.LogicalRelationships.Select(r => new BrowserTreeNodeViewModel("ModelRelation", r.Id, r.DisplayName, "LDM 关系", "REL")
                { CanDeleteRelation = true }))
            .Concat(doc.LogicalInheritances.Select(r => Relation(r.Id, r.Name, "LDM 继承")))
            .Concat(doc.BpmFlows.Select(r => Relation(r.Id, r.Label, "流程")))
            .Concat(doc.OomRelationships.Select(r => Relation(r.Id, r.Name, r.Kind.ToString())))
            .Concat(doc.DmmFlows.Select(r => Relation(r.Id, r.Label, "数据流")))
            .Concat(doc.EamLinks.Select(r => Relation(r.Id, r.Name, r.LinkType)))
            .Concat(doc.ProjectDependencies.Select(r => Relation(r.Id, r.DependencyType, "项目依赖")))
            .OrderBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase));
        return modelRoot;
    }

    /// <summary>刷新 RQM 需求追溯矩阵与仓库签入版本历史列表。</summary>
    private void RefreshRequirementsAndRevisions()
    {
        ModelDocument doc = _session.Document;
        Requirements.Clear();
        foreach (RequirementItem req in doc.Requirements)
        {
            string linkedDisplay = "全局模型";
            if (!string.IsNullOrWhiteSpace(req.LinkedModelObjectId))
            {
                Table? tbl = doc.FindTable(req.LinkedModelObjectId);
                ConceptualRelationship? cdmRel = doc.ConceptualRelationships.FirstOrDefault(r => string.Equals(r.Id, req.LinkedModelObjectId, StringComparison.Ordinal));
                BpmNode? bpm = doc.FindBpmNode(req.LinkedModelObjectId);
                OomClassifier? oom = doc.FindOomClassifier(req.LinkedModelObjectId);
                linkedDisplay = tbl is not null ? $"PDM 表 {tbl.GetQualifiedCode()}"
                    : cdmRel is not null ? $"CDM 关系 {cdmRel.DisplayName}"
                    : bpm is not null ? $"BPM 节点 {bpm.Name}"
                    : oom is not null ? $"OOM 类 {oom.Name}"
                    : req.LinkedModelObjectId;
            }

            Requirements.Add(new RequirementItemViewModel(
                req.Id, req.Code, req.Title, req.Description, req.Priority, req.Status, req.Owner, req.LinkedModelObjectId, linkedDisplay));
        }

        Revisions.Clear();
        foreach (ModelRevisionSnapshot rev in doc.Revisions)
        {
            Revisions.Add(new RevisionItemViewModel(
                rev.RevisionId,
                rev.VersionLabel,
                rev.Author,
                rev.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                rev.CommitMessage));
        }
    }

    /// <summary>将当前方言对应的 DBMS 配置模板（.xdb）加载到编辑器字段。</summary>
    private void LoadDbmsProfileEditor()
    {
        DbmsProfile profile = _session.Document.DbmsProfiles.FirstOrDefault(p => p.Dialect == SelectedDialect)
            ?? new DbmsProfile { Dialect = SelectedDialect, Name = SelectedDialect.ToString() };

        EditDbmsProfileName = profile.Name;
        EditDbmsPkTemplate = profile.PrimaryKeyNameTemplate;
        EditDbmsFkTemplate = profile.ForeignKeyNameTemplate;
        EditDbmsTypeMappingsText = string.Join(Environment.NewLine, profile.TypeMappings.Select(m => $"{m.LogicalType}={m.PhysicalTypeTemplate}"));
    }

    private void LoadSelectedCdmEntityIntoInspector()
    {
        ConceptualEntity? entity = string.IsNullOrWhiteSpace(SelectedCdmEntityId) ? null : _session.Document.FindConceptualEntity(SelectedCdmEntityId);
        if (entity is null)
        {
            ClearInspectorSelection();
            return;
        }

        EditCdmDisplayName = entity.DisplayName;
        EditCdmCode = entity.Code;
        EditCdmComment = entity.Comment;
    }

    private void LoadSelectedBpmNodeIntoInspector()
    {
        BpmNode? node = string.IsNullOrWhiteSpace(SelectedBpmNodeId) ? null : _session.Document.FindBpmNode(SelectedBpmNodeId);
        if (node is null)
        {
            ClearInspectorSelection();
            return;
        }

        EditBpmNodeName = node.Name;
        EditBpmNodeKindText = node.Kind.ToString();
        EditBpmNodePerformer = node.Performer;
        EditBpmNodeDescription = node.Description;
        EditBpmNodeLane = _session.Document.BpmLanes.FirstOrDefault(l => string.Equals(l.Id, node.LaneId, StringComparison.Ordinal));
    }

    private void LoadSelectedOomClassifierIntoInspector()
    {
        OomClassifier? cls = string.IsNullOrWhiteSpace(SelectedOomClassifierId) ? null : _session.Document.FindOomClassifier(SelectedOomClassifierId);
        if (cls is null)
        {
            ClearInspectorSelection();
            return;
        }

        EditOomName = cls.Name;
        EditOomDisplayName = cls.DisplayName;
        EditOomNamespace = cls.Namespace;
        EditOomKind = cls.Kind;
        EditOomComment = cls.Comment;
    }

    private void LoadSelectedTableIntoInspector()
    {
        Table? table = string.IsNullOrWhiteSpace(SelectedTableId) ? null : _session.Document.FindTable(SelectedTableId);
        if (table is null)
        {
            HasSelectedTable = false;
            OnPropertyChanged(nameof(HasNoSelection));
            SelectedTableColumns.Clear();
            SelectedTableKeys.Clear();
            SelectedTableIndexes.Clear();
            SelectedColumnItem = null;
            return;
        }

        EditTableDisplayName = table.DisplayName;
        EditTableCode = table.Code;
        EditTableSchema = table.Schema;
        EditTableComment = table.Comment;
        EditTablePackageName = table.PackageName ?? string.Empty;
        EditTableTablespace = table.Tablespace ?? string.Empty;
        InlineRenameText = table.DisplayName;
        SelectedTableTraceText = string.IsNullOrWhiteSpace(table.SourceObjectId)
            ? $"稳定 ID: {table.Id}"
            : $"稳定 ID: {table.Id} ｜ 来源追溯: {table.SourceObjectId}";

        string? previousColId = SelectedColumnItem?.Id;
        SelectedTableColumns.Clear();
        foreach (Column col in table.Columns)
        {
            bool isPk = table.IsPrimaryKeyColumn(col.Id);
            List<string> flags = [];
            if (isPk) flags.Add("PK");
            if (col.IsIdentity) flags.Add("自增");
            flags.Add(col.IsNullable ? "NULL" : "NOT NULL");

            SelectedTableColumns.Add(new ColumnItemViewModel
            {
                Id = col.Id, DisplayName = col.DisplayName, Code = col.Code, LogicalType = col.LogicalType,
                Length = col.Length, Precision = col.Precision, Scale = col.Scale, IsNullable = col.IsNullable,
                IsIdentity = col.IsIdentity, IsPrimaryKey = isPk, DefaultValue = col.DefaultValue, Comment = col.Comment,
                TypeBadge = FormatShortLogicalType(col, CurrentDocument.TargetDialect), FlagsText = string.Join(" · ", flags)
            });
        }

        SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => string.Equals(c.Id, previousColId, StringComparison.Ordinal))
            ?? SelectedTableColumns.FirstOrDefault();

        SelectedTableKeys.Clear();
        foreach (TableKey key in table.Keys)
        {
            string cols = string.Join(", ", key.ColumnIds.Select(id => table.FindColumn(id)?.Code ?? id));
            SelectedTableKeys.Add(new KeyItemViewModel { Id = key.Id, Name = key.Name, IsPrimary = key.IsPrimary, KindLabel = key.IsPrimary ? "PK 主键" : "UQ 唯一", BadgeColor = key.IsPrimary ? "gold" : "blue", ColumnsSummary = cols });
        }

        SelectedTableIndexes.Clear();
        foreach (TableIndex idx in table.Indexes)
        {
            string cols = string.Join(", ", idx.Columns.Select(c => $"{table.FindColumn(c.ColumnId)?.Code ?? c.ColumnId} {(c.Direction == IndexSortDirection.Descending ? "DESC" : "ASC")}"));
            SelectedTableIndexes.Add(new IndexItemViewModel { Id = idx.Id, Name = idx.Name, IsUnique = idx.IsUnique, KindLabel = idx.IsUnique ? "UNIQUE INDEX" : "INDEX", ColumnsSummary = cols });
        }
    }

    private void RefreshForeignKeys()
    {
        ForeignKeys.Clear();
        foreach (ForeignKey fk in _session.Document.ForeignKeys)
        {
            Table? child = _session.Document.FindTable(fk.ChildTableId);
            Table? parent = _session.Document.FindTable(fk.ParentTableId);
            string childCols = string.Join(", ", fk.ColumnPairs.Select(p => child?.FindColumn(p.ChildColumnId)?.Code ?? "?"));
            string parentCols = string.Join(", ", fk.ColumnPairs.Select(p => parent?.FindColumn(p.ParentColumnId)?.Code ?? "?"));

            ForeignKeys.Add(new ForeignKeyItemViewModel
            {
                Id = fk.Id, ConstraintName = fk.ConstraintName, DisplayName = fk.DisplayName,
                RelationSummary = $"{child?.Code ?? "?"}({childCols}) → {parent?.Code ?? "?"}({parentCols})",
                ActionsSummary = $"UPDATE: {fk.UpdateAction} ｜ DELETE: {fk.DeleteAction}"
            });
        }
    }

    private void RefreshLogicalEntities()
    {
        LogicalEntities.Clear();
        foreach (LogicalEntity entity in _session.Document.LogicalEntities)
        {
            Table? mappedTable = _session.Document.Tables.FirstOrDefault(t => string.Equals(t.SourceObjectId, entity.Id, StringComparison.Ordinal));
            LogicalEntities.Add(new LogicalEntityItemViewModel
            {
                Id = entity.Id, DisplayName = entity.DisplayName, Code = entity.Code,
                AttributesSummary = string.Join("、", entity.Attributes.Select(a => $"{a.DisplayName}({a.Code})")),
                TraceSummary = mappedTable is null ? "尚未转换为物理表" : $"已追溯 → {mappedTable.GetQualifiedCode()}"
            });
        }
    }

    private void RefreshOutputsAndDiagnostics()
    {
        DdlGenerationPlan plan = _ddlRegistry.GetPreviewGenerator(_session.Document.TargetDialect).Generate(_session.Document);
        DdlPreviewScript = plan.FullScript;
        GeneratedCodePreview = _codeGenerator.Generate(_session.Document, SelectedCodeLanguage);
        XsdPreviewText = _xsdGenerator.GenerateXsd(_session.Document);
        ReportPreviewText = _reportGenerator.Generate(_session.Document, SelectedReportFormat);
        RefreshDiagnostics(plan.Diagnostics);
    }

    private void RefreshDiagnostics(IReadOnlyList<ModelDiagnostic>? liveDiagnostics = null)
    {
        IReadOnlyList<ModelDiagnostic> activeDiagnostics = liveDiagnostics ?? _validator.Validate(_session.Document);
        List<ModelDiagnostic> combined = [.. _externalDiagnostics, .. activeDiagnostics];

        Diagnostics.Clear();
        foreach (ModelDiagnostic item in combined)
        {
            Diagnostics.Add(DiagnosticItemViewModel.From(item, item.Severity));
        }

        int errors = combined.Count(d => d.Severity == DiagnosticSeverity.Error);
        int warnings = combined.Count(d => d.Severity == DiagnosticSeverity.Warning);
        DiagnosticCounts = (errors, warnings, combined.Count);
    }

    private void RefreshImpactAnalysis(string objectId, string title)
    {
        ImpactTargetTitle = title;
        ImpactItems.Clear();
        foreach (ImpactAnalysisItem item in _impactService.Analyze(_session.Document, objectId))
        {
            ImpactItems.Add(new ImpactItemViewModel
            {
                Direction = item.Direction,
                DirectionColor = item.Direction switch
                {
                    "上游来源" => "cyan",
                    "下游派生" => "green",
                    "流程关联" or "下游流转" or "上游输入" => "orange",
                    "图纸符号" => "default",
                    _ => "blue"
                },
                ModelLayer = item.ModelLayer,
                ObjectTitle = item.ObjectTitle,
                RelationDetail = item.RelationDetail
            });
        }
    }

    private ModelDiffResult? _latestDiffResult;

    /// <summary>将当前模型差异比较结果导出为独立 HTML 差异报表。</summary>
    [RelayCommand]
    private async Task ExportComparisonReportHtmlAsync()
    {
        if (_latestDiffResult is null)
        {
            StatusMessage = "当前尚无模型差异比较结果，请先执行比较模型或快照对比。";
            return;
        }

        IModelComparisonReportGenerator generator = new ModelComparisonReportGenerator();
        string html = generator.GenerateHtml(DocumentDisplayName, _latestDiffResult);
        var saved = await ExportTextFileAsync("导出模型比较报告 (HTML)", $"{SanitizeFileName(DocumentDisplayName)}_DiffReport.html", "html", html);
        if (saved is { } file) StatusMessage = $"已导出模型差异比较报告 {file.LocalPath ?? file.FileName}。";
    }

    /// <summary>将当前模型差异比较结果导出为独立 Markdown 差异报表。</summary>
    [RelayCommand]
    private async Task ExportComparisonReportMarkdownAsync()
    {
        if (_latestDiffResult is null)
        {
            StatusMessage = "当前尚无模型差异比较结果，请先执行比较模型或快照对比。";
            return;
        }

        IModelComparisonReportGenerator generator = new ModelComparisonReportGenerator();
        string md = generator.GenerateMarkdown(DocumentDisplayName, _latestDiffResult);
        var saved = await ExportTextFileAsync("导出模型比较报告 (Markdown)", $"{SanitizeFileName(DocumentDisplayName)}_DiffReport.md", "md", md);
        if (saved is { } file) StatusMessage = $"已导出模型差异比较报告 {file.LocalPath ?? file.FileName}。";
    }

    private void LoadDiffPreview(ModelDiffResult diff)
    {
        _latestDiffResult = diff;
        _diffBaselineDocument = _session.Document;
        DiffSourceTitle = diff.SourceTitle;
        DiffItems.Clear();
        foreach (ModelDiffItem item in diff.Items)
        {
            DiffItems.Add(new DiffItemViewModel(item));
        }

        DiffStatsSummary = $"策略：{diff.Strategy} ｜ 新增 {diff.AddedCount} · 修改 {diff.ModifiedCount} · 删除 {diff.RemovedCount} · 待确认 {diff.PendingCount}";
        MigrationDdlPreview = _migrationDdlGenerator.GenerateMigrationScript(_session.Document, diff, SelectedDialect);
    }

    /// <summary>刷新序列、GLM 词汇表、.xem 扩展、GTL 模板及仓库分支/锁定/RBAC 角色视图状态。</summary>
    private void RefreshGovernanceAndRepositoryCollections()
    {
        ModelDocument doc = _session.Document;
        SyncCollection(Sequences, doc.Sequences);
        SyncCollection(GlossaryTerms, doc.GlossaryTerms);
        RefreshEnterpriseExtraCollections();
        SyncCollection(MetamodelExtensions, doc.MetamodelExtensions);

        ActiveBranch = doc.ActiveBranch;
        CurrentUserRole = doc.CurrentUserRole;
        CheckOutLockStatus = string.IsNullOrWhiteSpace(doc.CheckedOutBy)
            ? "未锁定（可签出）"
            : $"已由 {doc.CheckedOutBy} 签出锁定";

        CustomTemplateDef? firstTpl = doc.CustomTemplates.FirstOrDefault();
        if (firstTpl is not null && string.IsNullOrWhiteSpace(EditGtlTemplateBody))
        {
            EditGtlTemplateName = firstTpl.Name;
            EditGtlTemplateBody = firstTpl.TemplateBody;
            GtlTemplateOutput = _templateEngine.Evaluate(doc, firstTpl.TemplateBody);
        }
    }

    private void SelectFirstAvailableTable()
    {
        Table? first = _session.Document.Tables.FirstOrDefault();
        if (first is not null)
        {
            FocusTable(first.Id);
        }
        else
        {
            ClearInspectorSelection();
            RefreshCanvasProjection();
        }
    }

    private async Task ApplyThemeSafeAsync(bool isDark)
    {
        try
        {
            await _platformService.SetDarkModeAsync(isDark);
            StatusMessage = isDark ? "已切换至 Ant Design 暗色主题。" : "已切换至 Ant Design 亮色主题。";
        }
        catch (Exception ex)
        {
            StatusMessage = $"主题切换提示：{ex.Message}";
        }
    }

    private static void SyncCollection<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (T item in source)
        {
            target.Add(item);
        }
    }

    private static string FormatUmlVis(OomVisibility vis)
    {
        return vis switch
        {
            OomVisibility.Protected => "#",
            OomVisibility.Internal => "~",
            OomVisibility.Private => "-",
            _ => "+"
        };
    }

    private static string FormatShortLogicalType(Column col, DatabaseDialectKind dialect)
    {
        if (!string.IsNullOrWhiteSpace(col.DialectTypeOverride))
        {
            return col.DialectTypeOverride;
        }

        if (col.Format(dialect) is { } mapped) return mapped;
        return col.LogicalType switch
        {
            LogicalDataType.VarChar => $"VARCHAR({col.Length ?? 255})",
            LogicalDataType.NVarChar => $"NVARCHAR({col.Length ?? 255})",
            LogicalDataType.Char => $"CHAR({col.Length ?? 1})",
            LogicalDataType.Decimal => $"{(col.PreferNumeric ? "NUMERIC" : "DECIMAL")}({col.Precision ?? 18},{col.EffectiveScale})",
            LogicalDataType.Binary => col.Length.HasValue ? $"BINARY({col.Length})" : "BINARY",
            LogicalDataType.Integer => "INT",
            LogicalDataType.BigInteger => "BIGINT",
            LogicalDataType.SmallInteger => "SMALLINT",
            LogicalDataType.Boolean => "BOOL",
            LogicalDataType.DateTime => "DATETIME",
            _ => col.LogicalType.ToString().ToUpperInvariant()
        };
    }

    private static bool MatchesKeyword(string keyword, params string?[] fields)
    {
        return string.IsNullOrWhiteSpace(keyword) || fields.Any(f => !string.IsNullOrWhiteSpace(f) && f.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    private static int? ParseNullableInt(string? raw) => int.TryParse(raw?.Trim(), out int val) ? val : null;

    /// <summary>
    /// 清理建议文件名中的非法路径字符，供模型导出、源码导出与 PDF 打印共用。
    /// </summary>
    /// <param name="raw">原始文档或图纸名。</param>
    /// <returns>跨平台安全文件名。</returns>
    internal static string SanitizeFileName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "model";
        }

        char[] invalid = Path.GetInvalidFileNameChars();
        return new string(raw.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
    }

    private static string BuildSampleReverseSql()
    {
        return """
            CREATE TABLE [dbo].[Customers] (
                [CustomerId] BIGINT IDENTITY(1,1) NOT NULL,
                [CustomerName] NVARCHAR(160) NOT NULL,
                [Email] VARCHAR(160) NOT NULL,
                [RegionCode] VARCHAR(32) NULL,
                [VipLevel] INT NOT NULL DEFAULT (1),
                CONSTRAINT [PK_Customers] PRIMARY KEY ([CustomerId])
            );

            CREATE TABLE [dbo].[Invoices] (
                [InvoiceId] BIGINT IDENTITY(1,1) NOT NULL,
                [OrderId] BIGINT NOT NULL,
                [Amount] DECIMAL(18, 2) NOT NULL,
                [IssuedAt] DATETIME2 NOT NULL,
                CONSTRAINT [PK_Invoices] PRIMARY KEY ([InvoiceId])
            );

            CREATE TABLE [dbo].[OrgDepartments] (
                [DepartmentId] INT IDENTITY(1,1) NOT NULL,
                [DepartmentName] NVARCHAR(80) NOT NULL,
                [ManagerEmployeeId] INT NULL,
                CONSTRAINT [PK_OrgDepartments] PRIMARY KEY ([DepartmentId])
            );
            """;
    }
}
