using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Configuration;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Diagrams;
using Modeling.Domain.EnterpriseArchitecture;
using Modeling.Domain.Extensions;
using Modeling.Domain.Glossary;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Requirements;
using Modeling.Domain.Shared;
using Modeling.Domain.Validation;
using Modeling.Domain.Versioning;
using Modeling.Domain.XmlSchema;

namespace Modeling.Domain.Documents;

/// <summary>
/// 表示可独立保存与版本演进的多模型统一文档聚合根，覆盖 的全部核心与扩展模型家族：
/// CDM、LDM、PDM（含序列/检查约束/视图/触发器/存储过程）、BPM、OOM、XSM、RQM、EAM、DMM、GLM、FEM、PRJ、.xem 元模型扩展与 GTL 模板。
/// 数据库连接凭据独立保管，不写入模型文档中。
/// </summary>
public sealed class ModelDocument
{
    /// <summary>
    /// 当前应用程序原生支持的最新文档格式版本号（v4 扩展支持序列、检查约束、DMM/GLM/XEM/GTL、分支与显示偏好，向下兼容 v1~v3 文件）。
    /// </summary>
    public const int CurrentSchemaVersion = 4;

    /// <summary>
    /// 初始化多模型数据文档实例。
    /// </summary>
    public ModelDocument()
    {
    }

    /// <summary>
    /// 获取或设置模型文件的 JSON 架构版本号，用于版本迁移与未来版本兼容诊断。
    /// </summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>
    /// 获取或设置文档的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>独立 PDM 的源文档标识。只保存血缘，不随模型分发本机文件路径。</summary>
    public string? GeneratedFromDocumentId { get; set; }

    /// <summary>区分同一工程中从 CDM 和 LDM 分别生成的目标。</summary>
    public ModelKind? GeneratedFromKind { get; set; }

    /// <summary>
    /// 获取或设置文档的显示名称。
    /// </summary>
    public string DisplayName { get; set; } = "未命名多模型工程";

    /// <summary>
    /// 获取或设置文档的主模型类别。
    /// </summary>
    public ModelKind Kind { get; set; } = ModelKind.Physical;

    /// <summary>需保留扩展对象与外部引用的原生模型 XML。保存时将变更写回对应对象。</summary>
    public string? NativeModelXml { get; set; }

    /// <summary>原生 CDM/LDM 中记录的 PDM 标识及位置，供生成向导核验已有目标。</summary>
    public Dictionary<string, string> NativePdmTargets { get; set; } = [];

    /// <summary>
    /// 获取或设置物理模型目标数据库方言类型。
    /// </summary>
    public DatabaseDialectKind TargetDialect { get; set; } = DatabaseDialectKind.SqlServer;

    /// <summary>
    /// 获取或设置目标数据库方言版本标识（例如 <c>2022</c>、<c>16</c>、<c>8.0</c>）。
    /// </summary>
    public string TargetDialectVersion { get; set; } = "2022";

    /// <summary>记录本模型用过的各 DBMS 版本，切回时恢复源文件本。</summary>
    public Dictionary<DatabaseDialectKind, string> TargetDialectVersions { get; set; } = [];

    /// <summary>
    /// 获取或设置文档内登记的数据库架构名称集合。
    /// </summary>
    public List<string> Schemas { get; set; } = ["dbo"];

    /// <summary>
    /// 获取或设置物理模型可复用数据域集合（PDM PhysicalDomain）。
    /// </summary>
    public List<DataDomain> Domains { get; set; } = [];

    /// <summary>
    /// 获取或设置物理数据表集合（PDM Table）。
    /// </summary>
    public List<Table> Tables { get; set; } = [];

    /// <summary>物理模型的包定义，含空包及多级父子关系。旧工作台文件按已有表/图纸路径恢复。</summary>
    public List<PhysicalPackage> PhysicalPackages { get; set; } = [];

    /// <summary>
    /// 获取或设置物理外键引用集合（PDM Reference）。
    /// </summary>
    public List<ForeignKey> ForeignKeys { get; set; } = [];

    /// <summary>
    /// 获取或设置物理数据库视图集合（PDM View）。
    /// </summary>
    public List<DatabaseView> Views { get; set; } = [];

    /// <summary>
    /// 获取或设置物理表触发器集合（PDM Trigger）。
    /// </summary>
    public List<DatabaseTrigger> Triggers { get; set; } = [];

    /// <summary>
    /// 获取或设置物理存储过程集合（PDM StoredProcedure）。
    /// </summary>
    public List<StoredProcedure> StoredProcedures { get; set; } = [];

    /// <summary>
    /// 获取或设置物理数据库序列集合（PDM Sequence）。
    /// </summary>
    public List<DatabaseSequence> Sequences { get; set; } = [];

    /// <summary>
    /// 获取或设置物理数据库同义词集合（PDM Synonym）。
    /// </summary>
    public List<DatabaseSynonym> Synonyms { get; set; } = [];

    /// <summary>
    /// 获取或设置物理数据库角色/用户权限授予集合（PDM Grant）。
    /// </summary>
    public List<DatabaseGrant> Grants { get; set; } = [];

    /// <summary>
    /// 获取或设置物理多维星型/雪花模型立方体集合（PDM Multidimensional Cube）。
    /// </summary>
    public List<MultidimensionalCube> Cubes { get; set; } = [];

    /// <summary>
    /// 获取或设置持久化保存的 F4 Check Model 校验规则与拦截参数集。
    /// </summary>
    public PersistedCheckSettings? CheckSettings { get; set; }

    /// <summary>
    /// 获取或设置概念数据模型共享数据项集合（CDM DataItem）。
    /// </summary>
    public List<DataItem> DataItems { get; set; } = [];

    /// <summary>启用后，新增非主标识属性在唯一同名同类型候选存在时复用定义。</summary>
    public bool AllowDataItemReuse { get; set; } = true;

    /// <summary>开启后，新数据项必须使用独立代码。与允许复用同时开启时，按名称自动匹配。</summary>
    public bool UniqueDataItemCode { get; set; } = true;

    /// <summary>
    /// 获取或设置概念数据模型实体集合（CDM Entity）。
    /// </summary>
    public List<ConceptualEntity> ConceptualEntities { get; set; } = [];

    /// <summary>
    /// 获取或设置概念数据模型语义关系集合（支持 1:1、1:N 与 M:N 多对多）。
    /// </summary>
    public List<ConceptualRelationship> ConceptualRelationships { get; set; } = [];

    /// <summary>
    /// 获取或设置概念数据模型实体继承关系集合（CDM Inheritance）。
    /// </summary>
    public List<ConceptualInheritance> ConceptualInheritances { get; set; } = [];

    /// <summary>
    /// 获取或设置逻辑数据模型实体集合（LDM Entity）。
    /// </summary>
    public List<LogicalEntity> LogicalEntities { get; set; } = [];

    /// <summary>
    /// 获取或设置逻辑数据模型关系集合（LDM Relationship）。
    /// </summary>
    public List<LogicalRelationship> LogicalRelationships { get; set; } = [];

    /// <summary>
    /// 获取或设置逻辑数据模型实体继承集合（LDM Inheritance）。
    /// </summary>
    public List<LogicalInheritance> LogicalInheritances { get; set; } = [];

    /// <summary>
    /// 获取或设置业务流程模型组织单元泳道集合（BPM Swimlane）。
    /// </summary>
    public List<BpmLane> BpmLanes { get; set; } = [];

    /// <summary>源文件 BPM 包和子包，保留图纸与流程对象所属位置。</summary>
    public List<BpmPackage> BpmPackages { get; set; } = [];

    /// <summary>绑定源文件流程语言，决定 BPMN 2.0、Analysis 等记法的可用对象。</summary>
    public BpmProcessLanguage? BpmProcessLanguage { get; set; }

    /// <summary>流程模型引用的外部扩展定义。</summary>
    public List<BpmExtensionReference> BpmExtensionReferences { get; set; } = [];

    /// <summary>流程模型中由扩展定义声明的对象集合。</summary>
    public List<BpmExtendedCollection> BpmExtendedCollections { get; set; } = [];

    /// <summary>
    /// 获取或设置业务流程模型节点集合（开始/结束/流程/子流程/决策网关/资源存储）。
    /// </summary>
    public List<BpmNode> BpmNodes { get; set; } = [];

    /// <summary>
    /// 获取或设置业务流程模型流转连线集合（控制流与资源流）。
    /// </summary>
    public List<BpmFlow> BpmFlows { get; set; } = [];

    /// <summary>
    /// 获取或设置面向对象模型 UML 分类器集合（类/接口/抽象类/枚举）。
    /// </summary>
    public List<OomClassifier> OomClassifiers { get; set; } = [];

    /// <summary>UML 模型包及其父子层次。</summary>
    public List<OomPackage> OomPackages { get; set; } = [];

    /// <summary>
    /// 获取或设置面向对象模型 UML 关系集合（继承/实现/关联/聚合/组合/依赖）。
    /// </summary>
    public List<OomRelationship> OomRelationships { get; set; } = [];

    /// <summary>
    /// 获取或设置项目模型登记的关联模型文档集合（PRJ ModelDocument）。
    /// </summary>
    public List<ProjectDocumentItem> ProjectDocuments { get; set; } = [];

    /// <summary>
    /// 获取或设置项目模型文档之间的依赖关系集合（PRJ DependencyLink）。
    /// </summary>
    public List<ProjectDependencyLink> ProjectDependencies { get; set; } = [];

    /// <summary>
    /// 获取或设置 XML Schema 模型节点集合（XSM 元素、复合类型与属性）。
    /// </summary>
    public List<XsmItem> XsmItems { get; set; } = [];

    /// <summary>
    /// 获取或设置需求管理矩阵条目集合（RQM Requirement），可追溯绑定至任意模型对象。
    /// </summary>
    public List<RequirementItem> Requirements { get; set; } = [];

    /// <summary>需求模型中可以指向同一对象的多条独立追溯链接。</summary>
    public List<RequirementTraceLink> RequirementTraceLinks { get; set; } = [];

    /// <summary>
    /// 获取或设置企业架构分层节点集合（EAM 战略/业务/应用/数据/技术节点）。
    /// </summary>
    public List<EamNode> EamNodes { get; set; } = [];

    /// <summary>
    /// 获取或设置企业架构节点之间的支撑/实现/依赖关联集合（EAM Link）。
    /// </summary>
    public List<EamLink> EamLinks { get; set; } = [];

    /// <summary>
    /// 获取或设置自定义 DBMS 类型映射与命名模板配置集合。
    /// </summary>
    public List<DbmsProfile> DbmsProfiles { get; set; } = [];

    /// <summary>
    /// 获取或设置本地模型仓库签入版本快照集合（支持分支管理、三方合并、版本对比与一键回滚）。
    /// </summary>
    public List<ModelRevisionSnapshot> Revisions { get; set; } = [];

    /// <summary>
    /// 获取或设置数据移动与 ETL 血缘节点集合（DMM）。
    /// </summary>
    public List<DmmNode> DmmNodes { get; set; } = [];

    /// <summary>
    /// 获取或设置数据移动节点间的 ETL 数据流连线集合（DMM）。
    /// </summary>
    public List<DmmFlow> DmmFlows { get; set; } = [];

    /// <summary>
    /// 获取或设置企业业务词汇表术语集合（GLM Glossary）。
    /// </summary>
    public List<GlossaryTerm> GlossaryTerms { get; set; } = [];

    /// <summary>
    /// 获取或设置元模型扩展定义集合（对应 .xem 扩展）。
    /// </summary>
    public List<MetamodelExtension> MetamodelExtensions { get; set; } = [];

    /// <summary>
    /// 获取或设置用户可编辑的 GTL 风格自定义生成模板集合。
    /// </summary>
    public List<CustomTemplateDef> CustomTemplates { get; set; } = [];

    /// <summary>
    /// 获取或设置模型仓库当前活动分支名（默认 <c>main</c>）。
    /// </summary>
    public string ActiveBranch { get; set; } = "main";

    /// <summary>
    /// 获取或设置模型仓库当前签出锁定持有者（为空表示未锁定）。
    /// </summary>
    public string? CheckedOutBy { get; set; }

    /// <summary>
    /// 获取或设置当前会话角色权限策略（<c>Admin</c> / <c>Architect</c> / <c>Reviewer</c>）。
    /// </summary>
    public string CurrentUserRole { get; set; } = "Architect";

    /// <summary>
    /// 获取或设置文档包含的多张可视化图纸集合（支持同时承载 CDM/LDM/PDM/BPM/OOM/XSM/EAM/PRJ 图纸）。
    /// </summary>
    public List<Diagram> Diagrams { get; set; } = [];

    /// <summary>源文件模型指定的默认图纸，即使工作台先展示其他非空图纸也保留该引用。</summary>
    public string? DefaultDiagramId { get; set; }

    /// <summary>
    /// 根据稳定标识查找物理表对象。
    /// </summary>
    /// <param name="tableId">物理表稳定标识。</param>
    /// <returns>匹配到的物理表，不存在时返回 <c>null</c>。</returns>
    public Table? FindTable(string tableId)
    {
        return Tables.FirstOrDefault(table => string.Equals(table.Id, tableId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 根据稳定标识查找物理外键对象。
    /// </summary>
    /// <param name="foreignKeyId">外键稳定标识。</param>
    /// <returns>匹配到的外键对象，不存在时返回 <c>null</c>。</returns>
    public ForeignKey? FindForeignKey(string foreignKeyId)
    {
        return ForeignKeys.FirstOrDefault(fk => string.Equals(fk.Id, foreignKeyId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 根据稳定标识查找图纸对象。
    /// </summary>
    /// <param name="diagramId">图纸稳定标识。</param>
    /// <returns>匹配到的图纸对象，不存在时返回 <c>null</c>。</returns>
    public Diagram? FindDiagram(string diagramId)
    {
        return Diagrams.FirstOrDefault(diagram => string.Equals(diagram.Id, diagramId, StringComparison.Ordinal));
    }

    /// <summary>解析打开模型时应展示的图纸。旧文件可能没有指定默认图纸，或仍引用已删除的图纸。</summary>
    /// <returns>有效的默认图纸，否则返回文档中的第一张图纸。空文档返回 <c>null</c>，不改写原始引用。</returns>
    public Diagram? ResolveDefaultDiagram() =>
        (DefaultDiagramId is { } id ? FindDiagram(id) : null) ?? Diagrams.FirstOrDefault();

    /// <summary>
    /// 根据稳定标识查找概念数据项（DataItem）。
    /// </summary>
    /// <param name="dataItemId">数据项稳定标识。</param>
    /// <returns>匹配到的数据项或 <c>null</c>。</returns>
    public DataItem? FindDataItem(string dataItemId)
    {
        return DataItems.FirstOrDefault(item => string.Equals(item.Id, dataItemId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 根据稳定标识查找概念实体（CDM Entity）。
    /// </summary>
    /// <param name="entityId">概念实体稳定标识。</param>
    /// <returns>匹配到的概念实体或 <c>null</c>。</returns>
    public ConceptualEntity? FindConceptualEntity(string entityId)
    {
        return ConceptualEntities.FirstOrDefault(entity => string.Equals(entity.Id, entityId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 根据稳定标识查找逻辑实体（LDM Entity）。
    /// </summary>
    /// <param name="entityId">逻辑实体稳定标识。</param>
    /// <returns>匹配到的逻辑实体或 <c>null</c>。</returns>
    public LogicalEntity? FindLogicalEntity(string entityId)
    {
        return LogicalEntities.FirstOrDefault(entity => string.Equals(entity.Id, entityId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 根据稳定标识查找业务流程节点（BPM Node）。
    /// </summary>
    /// <param name="nodeId">流程节点稳定标识。</param>
    /// <returns>匹配到的流程节点或 <c>null</c>。</returns>
    public BpmNode? FindBpmNode(string nodeId)
    {
        return BpmNodes.FirstOrDefault(node => string.Equals(node.Id, nodeId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 根据稳定标识查找面向对象分类器（OOM Classifier）。
    /// </summary>
    /// <param name="classifierId">分类器稳定标识。</param>
    /// <returns>匹配到的分类器或 <c>null</c>。</returns>
    public OomClassifier? FindOomClassifier(string classifierId)
    {
        return OomClassifiers.FirstOrDefault(classifier => string.Equals(classifier.Id, classifierId, StringComparison.Ordinal));
    }

    /// <summary>
    /// 创建当前整个多模型文档的完整深拷贝快照，用于撤销重做与版本比较。
    /// </summary>
    /// <returns>与当前文档完全隔离的深拷贝实例。</returns>
    public ModelDocument Clone()
    {
        return new ModelDocument
        {
            SchemaVersion = SchemaVersion,
            Id = Id,
            GeneratedFromDocumentId = GeneratedFromDocumentId,
            GeneratedFromKind = GeneratedFromKind,
            DisplayName = DisplayName,
            Kind = Kind,
            NativeModelXml = NativeModelXml,
            NativePdmTargets = new(NativePdmTargets),
            TargetDialect = TargetDialect,
            TargetDialectVersion = TargetDialectVersion,
            TargetDialectVersions = new(TargetDialectVersions),
            Schemas = [.. Schemas],
            Domains = Domains.Select(domain => domain.Clone()).ToList(),
            Tables = Tables.Select(table => table.Clone()).ToList(),
            PhysicalPackages = [.. PhysicalPackages],
            ForeignKeys = ForeignKeys.Select(fk => fk.Clone()).ToList(),
            Views = Views.Select(view => view.Clone()).ToList(),
            Triggers = Triggers.Select(trigger => trigger.Clone()).ToList(),
            StoredProcedures = StoredProcedures.Select(proc => proc.Clone()).ToList(),
            Sequences = Sequences.Select(seq => seq.Clone()).ToList(),
            Synonyms = Synonyms.Select(syn => syn.Clone()).ToList(),
            Grants = Grants.Select(g => g.Clone()).ToList(),
            Cubes = Cubes.Select(c => c.Clone()).ToList(),
            CheckSettings = CheckSettings?.Clone(),
            AllowDataItemReuse = AllowDataItemReuse,
            UniqueDataItemCode = UniqueDataItemCode,
            DataItems = DataItems.Select(item => item.Clone()).ToList(),
            ConceptualEntities = ConceptualEntities.Select(entity => entity.Clone()).ToList(),
            ConceptualRelationships = ConceptualRelationships.Select(rel => rel.Clone()).ToList(),
            ConceptualInheritances = ConceptualInheritances.Select(inh => inh.Clone()).ToList(),
            LogicalEntities = LogicalEntities.Select(entity => entity.Clone()).ToList(),
            LogicalRelationships = LogicalRelationships.Select(rel => rel.Clone()).ToList(),
            LogicalInheritances = LogicalInheritances.Select(inh => inh.Clone()).ToList(),
            BpmPackages = BpmPackages.Select(p => p with { }).ToList(),
            BpmProcessLanguage = BpmProcessLanguage,
            BpmExtensionReferences = [.. BpmExtensionReferences],
            BpmExtendedCollections = BpmExtendedCollections.Select(c => c with { MemberIds = [.. c.MemberIds] }).ToList(),
            BpmLanes = BpmLanes.Select(lane => lane.Clone()).ToList(),
            BpmNodes = BpmNodes.Select(node => node.Clone()).ToList(),
            BpmFlows = BpmFlows.Select(flow => flow.Clone()).ToList(),
            OomClassifiers = OomClassifiers.Select(classifier => classifier.Clone()).ToList(),
            OomPackages = OomPackages.Select(p => p with { }).ToList(),
            OomRelationships = OomRelationships.Select(rel => rel.Clone()).ToList(),
            ProjectDocuments = ProjectDocuments.Select(doc => doc.Clone()).ToList(),
            ProjectDependencies = ProjectDependencies.Select(dep => dep.Clone()).ToList(),
            XsmItems = XsmItems.Select(item => item.Clone()).ToList(),
            Requirements = Requirements.Select(req => req.Clone()).ToList(),
            RequirementTraceLinks = RequirementTraceLinks.Select(link => link.Clone()).ToList(),
            EamNodes = EamNodes.Select(node => node.Clone()).ToList(),
            EamLinks = EamLinks.Select(link => link.Clone()).ToList(),
            DbmsProfiles = DbmsProfiles.Select(profile => profile.Clone()).ToList(),
            Revisions = Revisions.Select(rev => rev.Clone()).ToList(),
            DmmNodes = DmmNodes.Select(n => n.Clone()).ToList(),
            DmmFlows = DmmFlows.Select(f => f.Clone()).ToList(),
            GlossaryTerms = GlossaryTerms.Select(g => g.Clone()).ToList(),
            MetamodelExtensions = MetamodelExtensions.Select(x => x.Clone()).ToList(),
            CustomTemplates = CustomTemplates.Select(t => t.Clone()).ToList(),
            ActiveBranch = ActiveBranch,
            CheckedOutBy = CheckedOutBy,
            CurrentUserRole = CurrentUserRole,
            Diagrams = Diagrams.Select(diagram => diagram.Clone()).ToList(),
            DefaultDiagramId = DefaultDiagramId
        };
    }
}
