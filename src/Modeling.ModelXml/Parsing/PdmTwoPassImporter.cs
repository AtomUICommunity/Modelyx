using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;
using Modeling.Database.Dialects;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.ModelXml.Parsing;

/// <summary>
/// PDM XML 两遍解析导入器：第一遍按命名空间 URI 收集全部带 <c>Id</c> 的对象并保留原始定位，
/// 第二遍解析全部 <c>Ref</c> 引用以绑定域、键、外键列配对与图纸符号，同时输出未知元素、悬空引用、类型映射损失和外部快捷方式诊断。
/// </summary>
public sealed partial class PdmTwoPassImporter : IModelXmlImporter
{
    private static readonly DdlGeneratorRegistry PhysicalTypes = new(new ModelValidator());
    private const double PdmCoordinateScale = DiagramPageSetup.DiagramUnitsPerPdmCoordinate;

    private static readonly HashSet<string> SupportedModelCollections = new(StringComparer.Ordinal)
    {
        "Domains",
        "Tables",
        "Views",
        "Procedures",
        "Users",
        "References",
        "Packages",
        "PhysicalDiagrams",
        "DefaultDiagram",
        "DBMS",
        "GenerationOrigins",
        "BusinessRules",
        "DefaultGroups",
        "TargetModels",
        "SessionShortcuts"
    };

    /// <summary>
    /// 初始化 PDM 两遍解析导入器实例。
    /// </summary>
    public PdmTwoPassImporter()
    {
    }

    /// <summary>
    /// 解析 PDM XML 文本并转换为内部 <see cref="ModelDocument"/> 与详细兼容性诊断报告。
    /// </summary>
    /// <param name="xmlContent">PDM XML 原文。</param>
    /// <param name="sourceName">来源文件名，用于诊断报告中的行列定位。</param>
    /// <returns>包含转换模型与诊断清单的导入结果。</returns>
    public PdmImportResult ImportFromXml(string xmlContent, string sourceName)
    {
        string safeSource = string.IsNullOrWhiteSpace(sourceName) ? "import.pdm" : sourceName;
        XElement? model = ModelXmlInput.Read(xmlContent, safeSource, out ModelKind kind, out ModelDiagnostic? error);
        if (model is not null && kind == ModelKind.Physical)
        {
            return ImportModel(model, safeSource);
        }

        PdmImportResult failed = new();
        failed.Diagnostics.Add(error ?? new ModelDiagnostic("PDM003", DiagnosticSeverity.Error,
            "此文件不是物理数据模型。请通过多模型打开入口读取其他模型。", location: safeSource));
        return failed;
    }

    /// <summary>对已经核验过格式的物理模型执行两遍导入，统一打开入口复用同一份 XML 节点。</summary>
    /// <param name="modelElement">顶层物理模型定义。</param>
    /// <param name="safeSource">供诊断显示的源文件名称。</param>
    /// <returns>导入的模型、对象计数及兼容性诊断。</returns>
    internal static PdmImportResult ImportModel(XElement modelElement, string safeSource)
    {
        PdmImportResult result = new();
        (DatabaseDialectKind dialect, string dialectVersion, string defaultSchema) =
            ReadDatabaseTarget(modelElement, safeSource, result.Diagnostics);
        ModelDocument document = new()
        {
            SchemaVersion = ModelDocument.CurrentSchemaVersion,
            Id = PdmXmlNamespaces.GetAttributeText(modelElement, "ObjectID") ?? Guid.NewGuid().ToString("N"),
            DisplayName = PdmXmlNamespaces.GetAttributeText(modelElement, "Name") ?? Path.GetFileNameWithoutExtension(safeSource),
            Kind = ModelKind.Physical,
            TargetDialect = dialect,
            TargetDialectVersion = dialectVersion,
            Schemas = string.IsNullOrEmpty(defaultSchema) ? [] : [defaultSchema]
        };

        // 模型与包共享物理对象定义格式；先确定全部作用域，第二遍才解析跨包 Ref。
        XElement[] scopes = EnumeratePhysicalScopes(modelElement).ToArray();
        var packageByScope = new Dictionary<XElement, PhysicalPackage>();
        foreach (var scope in scopes.Skip(1))
        {
            string name = PdmXmlNamespaces.GetAttributeText(scope, "Name") ?? PdmXmlNamespaces.GetAttributeText(scope, "Code") ?? "Package";
            var parent = scope.Parent?.Parent;
            var package = new PhysicalPackage(PdmXmlNamespaces.GetAttributeText(scope, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                parent is null ? null : packageByScope.GetValueOrDefault(parent)?.Id, name,
                PdmXmlNamespaces.GetAttributeText(scope, "Code") ?? name);
            document.PhysicalPackages.Add(package);
            packageByScope.Add(scope, package);
        }
        var packageIndex = new PhysicalPackageIndex(document);
        PdmShortcutResolver shortcuts = new(modelElement);
        ReportUnknownModelChildrenAndShortcuts(scopes, shortcuts.Unresolved, safeSource, result.Diagnostics);

        // 第一遍索引映射：PDM XML Id -> 内部领域对象
        Dictionary<string, DataDomain> domainByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, Table> tableByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, Column> columnByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, Table> columnOwnerByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, string> databaseOwnersByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, TableKey> keyByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, ForeignKey> fkByXmlId = new(StringComparer.Ordinal);
        Dictionary<string, TableSymbol> tableSymbolByXmlId = new(StringComparer.Ordinal);

        // 记录需在第二遍通过 Ref 解析的原始 XML 元素
        List<(XElement Element, Column Column, Table Owner)> deferredColumnDomainRefs = [];
        List<(XElement Element, Table Table)> deferredTableKeyRefs = [];
        List<(XElement Element, ForeignKey Fk)> deferredReferenceElements = [];
        List<(XElement Element, Diagram Diagram)> deferredDiagramElements = [];

        // 各方言共享 User/Owner 引用格式，所有者也可能位于另一个包中。
        foreach (XElement user in scopes.SelectMany(scope => PdmXmlNamespaces.GetCollection(scope, "Users")?.Elements(PdmXmlNamespaces.ObjectNs + "User") ?? []))
        {
            string? ownerCode = PdmXmlNamespaces.GetAttributeText(user, "Code") ?? PdmXmlNamespaces.GetAttributeText(user, "Name");
            if (user.Attribute("Id") is { Value: var ownerId } && !string.IsNullOrWhiteSpace(ownerCode))
            {
                databaseOwnersByXmlId.TryAdd(ownerId, ownerCode);
            }
        }
        shortcuts.AddAliases(databaseOwnersByXmlId, "User");

        // ========== 第一遍扫描：收集全部对象定义与原始 ObjectID / 行列号 ==========
        foreach (XElement scope in scopes)
        {
            int firstDomain = document.Domains.Count, firstTable = document.Tables.Count;
            int firstReference = document.ForeignKeys.Count, firstDiagram = document.Diagrams.Count;
            CollectDomains(scope, document, domainByXmlId, safeSource, result.Diagnostics);
            CollectTablesAndColumns(
                scope,
                document,
                tableByXmlId,
                columnByXmlId,
                columnOwnerByXmlId,
                keyByXmlId,
                deferredColumnDomainRefs,
                deferredTableKeyRefs,
                defaultSchema,
                databaseOwnersByXmlId,
                safeSource,
                result);
            CollectReferencesPassOne(scope, document, fkByXmlId, deferredReferenceElements, safeSource);
            CollectDiagramsPassOne(scope, document, deferredDiagramElements);
            CollectViewsAndProcedures(scope, document, packageByScope.GetValueOrDefault(scope)?.Id, databaseOwnersByXmlId);
            if (packageByScope.TryGetValue(scope, out var ownerPackage))
            {
                // 引用按定义所在包归档；跨包连线两端仍在下一遍按 XML Ref 解析。
                string? path = packageIndex.GetPath(ownerPackage.Id);
                for (int i = firstDomain; i < document.Domains.Count; i++) document.Domains[i].PackageId = ownerPackage.Id;
                for (int i = firstReference; i < document.ForeignKeys.Count; i++) document.ForeignKeys[i].PackageId = ownerPackage.Id;
                for (int i = firstTable; i < document.Tables.Count; i++)
                {
                    document.Tables[i].PackageId = ownerPackage.Id;
                    document.Tables[i].PackageName = path;
                }
                for (int i = firstDiagram; i < document.Diagrams.Count; i++)
                {
                    document.Diagrams[i].PackageId = ownerPackage.Id;
                    document.Diagrams[i].PackageName = path;
                }
            }
        }

        // ========== 第二遍绑定：解析全部 Ref 引用并报告悬空引用 ==========
        shortcuts.AddAliases(domainByXmlId, "PhysicalDomain");
        shortcuts.AddAliases(tableByXmlId, "Table");
        shortcuts.AddAliases(columnByXmlId, "Column");
        shortcuts.AddAliases(keyByXmlId, "Key");
        shortcuts.AddAliases(fkByXmlId, "Reference");
        BindColumnDomainsPassTwo(deferredColumnDomainRefs, domainByXmlId, safeSource, result.Diagnostics);
        Dictionary<string, TableIndex> indexByXmlId = new(StringComparer.Ordinal);
        BindTableKeysAndIndexesPassTwo(deferredTableKeyRefs, columnByXmlId, keyByXmlId, indexByXmlId, safeSource, result.Diagnostics);
        BindReferencesPassTwo(deferredReferenceElements, tableByXmlId, columnByXmlId, keyByXmlId, indexByXmlId, dialect, safeSource, result.Diagnostics);
        BindDiagramSymbolsPassTwo(
            deferredDiagramElements,
            tableByXmlId,
            fkByXmlId,
            tableSymbolByXmlId,
            safeSource,
            result);

        var defaultRef = (string?)modelElement.Element(PdmXmlNamespaces.CollectionNs + "DefaultDiagram")?
            .Element(PdmXmlNamespaces.ObjectNs + "PhysicalDiagram")?.Attribute("Ref");
        if (defaultRef != null)
            document.DefaultDiagramId = deferredDiagramElements.FirstOrDefault(d => (string?)d.Element.Attribute("Id") == defaultRef).Diagram?.Id;

        // 若原文件不包含物理图纸，自动生成默认总图
        if (document.Diagrams.Count == 0)
        {
            Diagram fallbackDiagram = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "导入物理总图",
                Description = $"自动为 {safeSource} 生成的默认物理布局"
            };

            int i = 0;
            foreach (Table table in document.Tables)
            {
                fallbackDiagram.TableSymbols.Add(new TableSymbol
                {
                    Id = Guid.NewGuid().ToString("N"),
                    TableId = table.Id,
                    X = 60 + (i % 3) * 300,
                    Y = 60 + (i / 3) * 230,
                    Width = 250,
                    Height = Math.Max(128, 56 + table.Columns.Count * 24)
                });
                i++;
            }

            document.Diagrams.Add(fallbackDiagram);
        }

        result.Document = document;
        result.ImportedTableCount = document.Tables.Count;
        result.ImportedColumnCount = document.Tables.Sum(t => t.Columns.Count);
        result.ImportedForeignKeyCount = document.ForeignKeys.Count;
        result.ImportedDiagramCount = document.Diagrams.Count;
        result.ImportedSymbolCount = document.Diagrams.Sum(d => d.TableSymbols.Count + d.ForeignKeySymbols.Count);
        return result;
    }

    /// <summary>
    /// 从主模型沿 <c>Packages</c> 集合按文档顺序遍历内嵌定义；同一包的 <c>Ref</c> 占位不会作为新定义。
    /// </summary>
    /// <param name="modelElement">提供顶层和嵌套物理对象集合的主模型定义。</param>
    /// <returns>主模型及含实际定义的各级包元素。</returns>
    private static IEnumerable<XElement> EnumeratePhysicalScopes(XElement modelElement)
    {
        Stack<XElement> pending = new();
        pending.Push(modelElement);
        while (pending.TryPop(out XElement? scope))
        {
            yield return scope;
            XElement? packages = PdmXmlNamespaces.GetCollection(scope, "Packages");
            if (packages is null)
            {
                continue;
            }

            foreach (XElement package in packages.Elements(PdmXmlNamespaces.ObjectNs + "Package").Reverse())
            {
                if (package.Attribute("Id") is not null || package.Attribute("Ref") is null)
                {
                    pending.Push(package);
                }
            }
        }
    }

    /// <summary>
    /// 读取 DBMS 资源快捷方式，匹配已实现的方言族，并为其他源数据库保留位置诊断。
    /// </summary>
    /// <param name="modelElement">包含 DBMS 资源集合的模型定义。</param>
    /// <param name="sourceName">用户选择的 PDM 文件名。</param>
    /// <param name="diagnostics">兼容回退时写入诊断的收集器。</param>
    /// <returns>工作台的生成方言、可识别的版本及无所有者表的默认架构。</returns>
    private static (DatabaseDialectKind Dialect, string Version, string DefaultSchema) ReadDatabaseTarget(
        XElement modelElement, string sourceName, List<ModelDiagnostic> diagnostics)
    {
        XElement? resource = PdmXmlNamespaces.GetCollection(modelElement, "DBMS")?.Elements()
            .FirstOrDefault(element => element.Name.Namespace == PdmXmlNamespaces.ObjectNs);
        if (resource is null)
        {
            return (DatabaseDialectKind.SqlServer, "2022", "dbo");
        }

        string name = PdmXmlNamespaces.GetAttributeText(resource, "Name") ?? string.Empty;
        string code = PdmXmlNamespaces.GetAttributeText(resource, "Code") ?? string.Empty;
        string version = Regex.Match(name, @"\b\d+(?:\.(?:\d+|x))*(?:[gc](?:r\d+)?)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Value;
        if (code.StartsWith("MSSQLSRV", StringComparison.OrdinalIgnoreCase)
            || name.Contains("SQL Server", StringComparison.OrdinalIgnoreCase))
        {
            return (DatabaseDialectKind.SqlServer, version.Length > 0 ? version : "2022", "dbo");
        }

        if (code.StartsWith("PGSQL", StringComparison.OrdinalIgnoreCase)
            || name.Contains("PostgreSQL", StringComparison.OrdinalIgnoreCase))
        {
            return (DatabaseDialectKind.PostgreSql, version.Length > 0 ? version : "16", "public");
        }

        if (code.StartsWith("MYSQL", StringComparison.OrdinalIgnoreCase)
            || name.Contains("MySQL", StringComparison.OrdinalIgnoreCase))
        {
            return (DatabaseDialectKind.MySql, version.Length > 0 ? version : "8.0", string.Empty);
        }

        if (code.StartsWith("SYASA", StringComparison.OrdinalIgnoreCase)
            || name.Contains("SQL Anywhere", StringComparison.OrdinalIgnoreCase))
        {
            return (DatabaseDialectKind.SqlAnywhere, version.Length > 0 ? version : "16", string.Empty);
        }

        if (name.Contains("Oracle", StringComparison.OrdinalIgnoreCase) || code.StartsWith("ORA", StringComparison.OrdinalIgnoreCase))
            return (DatabaseDialectKind.Oracle, version.Length > 0 ? version : "19c", string.Empty);
        if (name.Contains("DB2", StringComparison.OrdinalIgnoreCase) || code.StartsWith("DB2", StringComparison.OrdinalIgnoreCase))
            return (DatabaseDialectKind.Db2, version.Length > 0 ? version : "11.5", string.Empty);
        if (name.Contains("HANA", StringComparison.OrdinalIgnoreCase) || code.StartsWith("SAPHANA", StringComparison.OrdinalIgnoreCase))
            return (DatabaseDialectKind.SapHana, version.Length > 0 ? version : "2.0", string.Empty);
        if (name.Contains("SQLite", StringComparison.OrdinalIgnoreCase) || code.StartsWith("SQLITE", StringComparison.OrdinalIgnoreCase))
            return (DatabaseDialectKind.Sqlite, version.Length > 0 ? version : "3", string.Empty);

        string label = name.Length > 0 ? name : code.Length > 0 ? code : "未标识";
        diagnostics.Add(new ModelDiagnostic(
            "PDM205",
            DiagnosticSeverity.Warning,
            $"源数据库“{label}”尚无对应的 DDL 适配器。模型已导入，DDL 预览使用 SQL Server 兼容方言。",
            location: PdmXmlNamespaces.FormatLineLocation(resource, sourceName),
            suggestion: "生成 SQL 前请选择实际使用的目标数据库并校验类型及约束。"));
        return (DatabaseDialectKind.SqlServer, "2022", "dbo");
    }

    /// <summary>
    /// 扫描各物理对象作用域中的未知扩展集合与全模型外部快捷方式，按文件行列位置记录兼容性诊断。
    /// </summary>
    /// <param name="scopes">以主模型为第一项并按原顺序列出内嵌包的作用域。</param>
    /// <param name="unresolvedShortcuts">已排除有效内部引用和 DBMS 资源的快捷方式定义。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <param name="diagnostics">诊断收集器。</param>
    private static void ReportUnknownModelChildrenAndShortcuts(
        IReadOnlyList<XElement> scopes,
        IReadOnlyList<XElement> unresolvedShortcuts,
        string sourceName,
        List<ModelDiagnostic> diagnostics)
    {
        foreach (XElement child in scopes.SelectMany(scope => scope.Elements()))
        {
            if (child.Name.Namespace == PdmXmlNamespaces.CollectionNs
                && !SupportedModelCollections.Contains(child.Name.LocalName))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "PDM203",
                    DiagnosticSeverity.Info,
                    $"发现暂未映射的扩展集合元素 <{child.Name.LocalName}>，导入时已保留主体模型并跳过该扩展。",
                    location: PdmXmlNamespaces.FormatLineLocation(child, sourceName),
                    suggestion: "当前批次聚焦表、列、键、索引、外键、数据域及物理图纸符号。"));
            }
        }

        foreach (XElement shortcut in unresolvedShortcuts)
        {
            string name = PdmXmlNamespaces.GetAttributeText(shortcut, "Name") ?? shortcut.Attribute("Id")?.Value ?? "Shortcut";
            string targetId = PdmXmlNamespaces.GetAttributeText(shortcut, "TargetID") ?? "未知目标";
            diagnostics.Add(new ModelDiagnostic(
                "PDM204",
                DiagnosticSeverity.Warning,
                $"检测到外部模型快捷方式“{name}”（TargetID={targetId}），外部模型尚未加载，未展开为本地物理表。",
                location: PdmXmlNamespaces.FormatLineLocation(shortcut, sourceName),
                suggestion: "请先导入目标模型文件或在当前模型中显式创建引用表。"));
        }
    }

    /// <summary>
    /// 第一遍收集物理数据域（<c>{object}PhysicalDomain</c>）定义。
    /// </summary>
    /// <param name="modelElement">主模型或包定义节点。</param>
    /// <param name="document">目标文档。</param>
    /// <param name="domainByXmlId">XML Id 到数据域的索引字典。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <param name="diagnostics">诊断收集器。</param>
    private static void CollectDomains(
        XElement modelElement,
        ModelDocument document,
        Dictionary<string, DataDomain> domainByXmlId,
        string sourceName,
        List<ModelDiagnostic> diagnostics)
    {
        XElement? domainsCol = PdmXmlNamespaces.GetCollection(modelElement, "Domains");
        if (domainsCol is null)
        {
            return;
        }

        foreach (XElement domainElem in domainsCol.Elements(PdmXmlNamespaces.ObjectNs + "PhysicalDomain"))
        {
            string? xmlId = domainElem.Attribute("Id")?.Value;
            if (string.IsNullOrWhiteSpace(xmlId))
            {
                continue;
            }

            string rawType = PdmXmlNamespaces.GetAttributeText(domainElem, "DataType") ?? "varchar(255)";
            int? length = ParseOptionalInt(PdmXmlNamespaces.GetAttributeText(domainElem, "Length"));
            int? precision = ParseOptionalInt(PdmXmlNamespaces.GetAttributeText(domainElem, "Precision"));
            (LogicalDataType mappedType, int? parsedLen, int? parsedPrec, int? parsedScale, bool isLossy) = MapPdmDataType(rawType, length, precision, document.TargetDialect);

            if (PdmPhysicalTypeHint.Read(domainElem, document.TargetDialect) is { } hint)
                (mappedType, parsedLen, parsedPrec, parsedScale, isLossy) = (hint.Type, hint.Length, hint.Precision, hint.Scale, false);
            if (isLossy)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "PDM202",
                    DiagnosticSeverity.Warning,
                    $"数据域“{PdmXmlNamespaces.GetAttributeText(domainElem, "Name")}”的原始类型“{rawType}”无精确等价逻辑类型，已回退映射为 {mappedType}。",
                    location: PdmXmlNamespaces.FormatLineLocation(domainElem, sourceName)));
            }

            DataDomain domain = new()
            {
                Id = PdmXmlNamespaces.GetAttributeText(domainElem, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                DisplayName = PdmXmlNamespaces.GetAttributeText(domainElem, "Name") ?? xmlId,
                Code = PdmXmlNamespaces.GetAttributeText(domainElem, "Code") ?? xmlId,
                LogicalType = mappedType,
                Length = parsedLen,
                Precision = parsedPrec,
                Scale = parsedScale,
                RawDataType = rawType,
                RawTypeDialect = document.TargetDialect,
                Comment = PdmXmlNamespaces.GetAttributeText(domainElem, "Comment") ?? string.Empty
            };

            domain.RawTypeSignature = domain.GetTypeSignature();
            document.Domains.Add(domain);
            domainByXmlId[xmlId] = domain;
        }
    }

    /// <summary>
    /// 第一遍收集所有物理表、列以及键定义并登记其 XML Id 映射。
    /// </summary>
    /// <param name="modelElement">主模型或包定义节点。</param>
    /// <param name="document">目标文档。</param>
    /// <param name="tableByXmlId">表 XML Id 索引。</param>
    /// <param name="columnByXmlId">列 XML Id 索引。</param>
    /// <param name="columnOwnerByXmlId">列所属表索引。</param>
    /// <param name="keyByXmlId">键 XML Id 索引。</param>
    /// <param name="deferredColumnDomainRefs">待第二遍解析域引用的列列表。</param>
    /// <param name="deferredTableKeyRefs">待第二遍绑定键列与主键的表列表。</param>
    /// <param name="defaultSchema">源表无所有者时使用的目标方言默认架构。</param>
    /// <param name="databaseOwnersByXmlId">数据库用户（对象所有者）的 XML Id 到代码的映射。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <param name="result">导入结果（用于追加诊断）。</param>
    private static void CollectTablesAndColumns(
        XElement modelElement,
        ModelDocument document,
        Dictionary<string, Table> tableByXmlId,
        Dictionary<string, Column> columnByXmlId,
        Dictionary<string, Table> columnOwnerByXmlId,
        Dictionary<string, TableKey> keyByXmlId,
        List<(XElement Element, Column Column, Table Owner)> deferredColumnDomainRefs,
        List<(XElement Element, Table Table)> deferredTableKeyRefs,
        string defaultSchema,
        Dictionary<string, string> databaseOwnersByXmlId,
        string sourceName,
        PdmImportResult result)
    {
        XElement? tablesCol = PdmXmlNamespaces.GetCollection(modelElement, "Tables");
        if (tablesCol is null)
        {
            return;
        }

        foreach (XElement tableElem in tablesCol.Elements(PdmXmlNamespaces.ObjectNs + "Table"))
        {
            string? tableXmlId = tableElem.Attribute("Id")?.Value;
            if (tableXmlId is null && tableElem.Attribute("Ref") is not null)
            {
                continue;
            }

            string objectId = PdmXmlNamespaces.GetAttributeText(tableElem, "ObjectID") ?? tableXmlId ?? Guid.NewGuid().ToString("N");
            string name = PdmXmlNamespaces.GetAttributeText(tableElem, "Name") ?? "UnnamedTable";
            string code = PdmXmlNamespaces.GetAttributeText(tableElem, "Code") ?? name;
            string schema = defaultSchema;
            string? ownerRef = PdmXmlNamespaces.GetCollection(tableElem, "Owner")?.Elements().FirstOrDefault()?.Attribute("Ref")?.Value;
            if (ownerRef is not null)
            {
                if (databaseOwnersByXmlId.TryGetValue(ownerRef, out string? owner))
                {
                    schema = owner;
                    if (!document.Schemas.Contains(schema, StringComparer.OrdinalIgnoreCase))
                    {
                        document.Schemas.Add(schema);
                    }
                }
                else
                {
                    result.Diagnostics.Add(new ModelDiagnostic("PDM207", DiagnosticSeverity.Warning,
                        $"表“{code}”的所有者引用无法解析。请在生成 SQL 前确认适用的所有者。",
                        location: PdmXmlNamespaces.FormatLineLocation(tableElem, sourceName)));
                }
            }

            Table table = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Schema = schema,
                UsesDefaultSchema = ownerRef is null,
                DisplayName = name,
                Code = code,
                Comment = PdmXmlNamespaces.GetAttributeText(tableElem, "Comment") ?? string.Empty,
                SourceObjectId = objectId
            };

            // 收集列定义
            XElement? columnsCol = PdmXmlNamespaces.GetCollection(tableElem, "Columns");
            table.IsSourcePlaceholder = columnsCol == null || !columnsCol.HasElements;
            if (columnsCol is not null)
            {
                foreach (XElement colElem in columnsCol.Elements(PdmXmlNamespaces.ObjectNs + "Column"))
                {
                    string? colXmlId = colElem.Attribute("Id")?.Value;
                    string colObjectId = PdmXmlNamespaces.GetAttributeText(colElem, "ObjectID") ?? colXmlId ?? Guid.NewGuid().ToString("N");
                    string colName = PdmXmlNamespaces.GetAttributeText(colElem, "Name") ?? "UnnamedColumn";
                    string colCode = PdmXmlNamespaces.GetAttributeText(colElem, "Code") ?? colName;
                    string? rawType = PdmXmlNamespaces.GetAttributeText(colElem, "DataType");
                    int? len = ParseOptionalInt(PdmXmlNamespaces.GetAttributeText(colElem, "Length"));
                    int? prec = ParseOptionalInt(PdmXmlNamespaces.GetAttributeText(colElem, "Precision"));
                    bool mandatory = string.Equals(PdmXmlNamespaces.GetAttributeText(colElem, "Column.Mandatory"), "1", StringComparison.Ordinal);
                    string? defaultValue = PdmXmlNamespaces.GetAttributeText(colElem, "DefaultValue");
                    bool autoDefault = document.TargetDialect == DatabaseDialectKind.SqlAnywhere
                        && string.Equals(defaultValue?.Trim(), "AUTOINCREMENT", StringComparison.OrdinalIgnoreCase);
                    bool identity = autoDefault || (PdmXmlNamespaces.GetAttributeText(colElem, "Column.Identity")
                        ?? PdmXmlNamespaces.GetAttributeText(colElem, "Identity")) == "1";

                    if (string.IsNullOrWhiteSpace(rawType) && PdmXmlNamespaces.GetCollection(colElem, "Domain") == null)
                        result.Diagnostics.Add(new ModelDiagnostic("PDM208", DiagnosticSeverity.Warning,
                            $"列“{code}.{colCode}”没有类型或数据域，暂按 NVarChar 处理，请在建库前确认类型。",
                            table.Id, PdmXmlNamespaces.FormatLineLocation(colElem, sourceName)));
                    LogicalDataType logicalType = LogicalDataType.NVarChar;
                    int? finalLen = len;
                    int? finalPrec = prec;
                    int? finalScale = null;
                    string? rawOverride = null;
                    // SQL Server NUMERIC 仍可编辑精度，不将自动生成的类型冻结为手工覆写。
                    bool numeric = document.TargetDialect == DatabaseDialectKind.SqlServer
                        && rawType?.TrimStart().StartsWith("numeric(", StringComparison.OrdinalIgnoreCase) == true;

                    if (!string.IsNullOrWhiteSpace(rawType))
                    {
                        (logicalType, finalLen, finalPrec, finalScale, bool isLossy) = MapPdmDataType(rawType, len, prec, document.TargetDialect);
                        if (PdmPhysicalTypeHint.Read(colElem, document.TargetDialect) is { } hint)
                        {
                            (logicalType, finalLen, finalPrec, finalScale) = (hint.Type, hint.Length, hint.Precision, hint.Scale);
                            if (hint.OverridesType) rawOverride = rawType;
                        }
                        else if (isLossy)
                        {
                            rawOverride = rawType;
                            result.Diagnostics.Add(new ModelDiagnostic(
                                "PDM202",
                                DiagnosticSeverity.Warning,
                                $"列“{code}.{colCode}”的数据类型“{rawType}”存在映射损失，已回退为 {logicalType}（保留原始类型记录）。",
                                table.Id,
                                PdmXmlNamespaces.FormatLineLocation(colElem, sourceName),
                                "可在右侧属性面板微调目标方言物理类型。"));
                        }
                        else if (document.TargetDialect != DatabaseDialectKind.SqlAnywhere &&
                            (rawType.Contains('(') || len is null && prec is null))
                        {
                            // MONEY、NVARCHAR(MAX) 和带时间精度等有明确厂商含义，不能回退为默认声明。
                            var inferred = new Column { LogicalType = logicalType, PreferNumeric = numeric, Length = finalLen, Precision = finalPrec, Scale = finalScale };
                            string normal = PhysicalTypes.FormatColumnType(document.TargetDialect, inferred);
                            if (!string.Equals(normal.Replace(" ", ""), rawType.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                                rawOverride = rawType;
                        }
                    }

                    Column column = new()
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        DisplayName = colName,
                        Code = colCode,
                        LogicalType = logicalType,
                        DialectTypeOverride = rawOverride,
                        Length = finalLen,
                        Precision = finalPrec,
                        Scale = finalScale,
                        PreferNumeric = numeric,
                        IsNullable = !mandatory,
                        IsIdentity = identity,
                        DefaultValue = autoDefault ? null : defaultValue,
                        ComputedExpression = PdmXmlNamespaces.GetAttributeText(colElem, "ComputedExpression"),
                        CheckExpression = PdmXmlNamespaces.GetAttributeText(colElem, "ServerCheckExpression"),
                        Comment = PdmXmlNamespaces.GetAttributeText(colElem, "Comment") ?? string.Empty,
                        SourceObjectId = colObjectId
                    };

                    table.Columns.Add(column);

                    if (!string.IsNullOrWhiteSpace(colXmlId))
                    {
                        columnByXmlId[colXmlId] = column;
                        columnOwnerByXmlId[colXmlId] = table;
                    }

                    if (PdmXmlNamespaces.GetCollection(colElem, "Domain") is not null)
                    {
                        deferredColumnDomainRefs.Add((colElem, column, table));
                    }
                }
            }

            // 第一遍收集键壳体（第二遍再解析 Key.Columns 与 PrimaryKey 的 Ref）
            XElement? keysCol = PdmXmlNamespaces.GetCollection(tableElem, "Keys");
            if (keysCol is not null)
            {
                foreach (XElement keyElem in keysCol.Elements(PdmXmlNamespaces.ObjectNs + "Key"))
                {
                    string? keyXmlId = keyElem.Attribute("Id")?.Value;
                    TableKey key = new()
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Name = PdmXmlNamespaces.GetAttributeText(keyElem, "Code")
                            ?? PdmXmlNamespaces.GetAttributeText(keyElem, "Name")
                            ?? $"K_{table.Code}",
                        IsPrimary = false,
                        SourceObjectId = PdmXmlNamespaces.GetAttributeText(keyElem, "ObjectID") ?? keyXmlId
                    };

                    table.Keys.Add(key);
                    if (!string.IsNullOrWhiteSpace(keyXmlId))
                    {
                        keyByXmlId[keyXmlId] = key;
                    }
                }
            }

            // 只读当前表直接拥有的触发器，不执行模板、SQL 或脚本。
            foreach (var trigger in PdmXmlNamespaces.GetCollection(tableElem, "Triggers")?.Elements(PdmXmlNamespaces.ObjectNs + "Trigger") ?? [])
            {
                if (trigger.Attribute("Id") is not { } xmlId) continue;
                string? Read(string key) => PdmXmlNamespaces.GetAttributeText(trigger, key);
                document.Triggers.Add(new DatabaseTrigger
                {
                    Id = Read("ObjectID") ?? xmlId.Value, TableId = table.Id,
                    Name = Read("Code") ?? Read("Name") ?? "",
                    Timing = Read("Time") ?? Read("Timing") ?? "", Event = Read("Event") ?? "",
                    BodySql = Read("Definition") ?? Read("Body") ?? "", Comment = Read("Comment") ?? ""
                });
            }
            document.Tables.Add(table);
            if (!string.IsNullOrWhiteSpace(tableXmlId))
            {
                tableByXmlId[tableXmlId] = table;
            }

            deferredTableKeyRefs.Add((tableElem, table));
        }
    }

    /// <summary>
    /// 第一遍收集外键引用（<c>{object}Reference</c>）的基础属性并暂存待第二遍绑定父子表和列配对。
    /// </summary>
    /// <param name="modelElement">主模型或包定义节点。</param>
    /// <param name="document">目标文档。</param>
    /// <param name="fkByXmlId">外键 XML Id 索引。</param>
    /// <param name="deferredReferenceElements">待第二遍处理的引用列表。</param>
    /// <param name="sourceName">源文件名。</param>
    private static void CollectReferencesPassOne(
        XElement modelElement,
        ModelDocument document,
        Dictionary<string, ForeignKey> fkByXmlId,
        List<(XElement Element, ForeignKey Fk)> deferredReferenceElements,
        string sourceName)
    {
        XElement? refsCol = PdmXmlNamespaces.GetCollection(modelElement, "References");
        if (refsCol is null)
        {
            return;
        }

        foreach (XElement refElem in refsCol.Elements(PdmXmlNamespaces.ObjectNs + "Reference"))
        {
            string? refXmlId = refElem.Attribute("Id")?.Value;
            if (refXmlId is null && refElem.Attribute("Ref") is not null)
            {
                continue;
            }

            string name = PdmXmlNamespaces.GetAttributeText(refElem, "Name") ?? "Reference";
            string code = PdmXmlNamespaces.GetAttributeText(refElem, "Code") ?? name;

            ForeignKey fk = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                DisplayName = name,
                ConstraintName = PdmXmlNamespaces.GetAttributeText(refElem, "ForeignKeyConstraintName") ?? PdmXmlNamespaces.GetAttributeText(refElem, "ConstraintName") ?? code,
                ChildCardinality = PdmXmlNamespaces.GetAttributeText(refElem, "Cardinality"),
                UpdateAction = MapPdmConstraintRule(PdmXmlNamespaces.GetAttributeText(refElem, "UpdateConstraint")),
                DeleteAction = MapPdmConstraintRule(PdmXmlNamespaces.GetAttributeText(refElem, "DeleteConstraint")),
                Comment = PdmXmlNamespaces.GetAttributeText(refElem, "Comment") ?? string.Empty,
                SourceObjectId = PdmXmlNamespaces.GetAttributeText(refElem, "ObjectID") ?? refXmlId ?? sourceName
            };

            document.ForeignKeys.Add(fk);
            if (!string.IsNullOrWhiteSpace(refXmlId))
            {
                fkByXmlId[refXmlId] = fk;
            }

            deferredReferenceElements.Add((refElem, fk));
        }
    }

    /// <summary>
    /// 第一遍收集物理图纸（<c>{object}PhysicalDiagram</c>）外壳。
    /// </summary>
    /// <param name="modelElement">主模型或包定义节点。</param>
    /// <param name="document">目标文档。</param>
    /// <param name="deferredDiagramElements">待第二遍绑定符号的图纸元素列表。</param>
    private static void CollectDiagramsPassOne(
        XElement modelElement,
        ModelDocument document,
        List<(XElement Element, Diagram Diagram)> deferredDiagramElements)
    {
        XElement? diagramsCol = PdmXmlNamespaces.GetCollection(modelElement, "PhysicalDiagrams");
        if (diagramsCol is null)
        {
            return;
        }

        foreach (XElement diagElem in diagramsCol.Elements(PdmXmlNamespaces.ObjectNs + "PhysicalDiagram"))
        {
            // 跳过仅作为 Ref 的占位元素
            if (diagElem.Attribute("Id") is null && diagElem.Attribute("Ref") is not null)
            {
                continue;
            }

            Diagram diagram = new()
            {
                Id = PdmXmlNamespaces.GetAttributeText(diagElem, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                Name = PdmXmlNamespaces.GetAttributeText(diagElem, "Name") ?? "PhysicalDiagram",
                Code = PdmXmlNamespaces.GetAttributeText(diagElem, "Code"),
                Description = PdmXmlNamespaces.GetAttributeText(diagElem, "Comment") ?? string.Empty,
                PageSetup = PdmDiagramPageSetupReader.Read(diagElem),
                DisplayPreferences = ErRelationshipNotationXml.Read(diagElem)
            };

            document.Diagrams.Add(diagram);
            deferredDiagramElements.Add((diagElem, diagram));
        }
    }

    /// <summary>
    /// 第二遍解析列对物理数据域的 <c>Ref</c> 引用，未显式覆盖类型时从域继承类型与精度参数。
    /// </summary>
    /// <param name="deferredColumns">包含域引用元素的列清单。</param>
    /// <param name="domainByXmlId">第一遍建立的数据域索引。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <param name="diagnostics">诊断集合。</param>
    private static void BindColumnDomainsPassTwo(
        List<(XElement Element, Column Column, Table Owner)> deferredColumns,
        Dictionary<string, DataDomain> domainByXmlId,
        string sourceName,
        List<ModelDiagnostic> diagnostics)
    {
        foreach ((XElement colElem, Column column, Table owner) in deferredColumns)
        {
            XElement? domainRefElem = PdmXmlNamespaces.GetObjectReference(colElem, "Domain", "PhysicalDomain");
            string? refId = PdmXmlNamespaces.GetReferenceId(domainRefElem);
            if (string.IsNullOrWhiteSpace(refId))
            {
                continue;
            }

            if (domainByXmlId.TryGetValue(refId, out DataDomain? domain))
            {
                column.DomainId = domain.Id;
                if (string.IsNullOrWhiteSpace(PdmXmlNamespaces.GetAttributeText(colElem, "DataType")))
                {
                    column.LogicalType = domain.LogicalType;
                    column.Length ??= domain.Length;
                    column.Precision ??= domain.Precision;
                    column.Scale ??= domain.Scale;
                    // 仅通过 Domain Ref 声明的列也应继承域的厂商类型；裸数字/字符类型的独立长度仍按列参数渲染。
                    if (domain.RawTypeDialect is { } dialect && !string.IsNullOrWhiteSpace(domain.RawDataType))
                    {
                        var mapped = MapPdmDataType(domain.RawDataType, domain.Length ?? domain.Precision, domain.Scale, dialect);
                        if (mapped.IsLossy || dialect != DatabaseDialectKind.SqlAnywhere &&
                            domain.RawDataType.Contains('(') && !string.Equals(PhysicalTypes.FormatColumnType(dialect, column).Replace(" ", ""),
                                domain.RawDataType.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                            column.DialectTypeOverride = domain.RawDataType;
                    }
                }
            }
            else
            {
                diagnostics.Add(new ModelDiagnostic(
                    "PDM201",
                    DiagnosticSeverity.Warning,
                    $"列“{owner.Code}.{column.Code}”引用的数据域 Ref=\"{refId}\" 不存在（悬空引用）。",
                    owner.Id,
                    PdmXmlNamespaces.FormatLineLocation(domainRefElem!, sourceName)));
            }
        }
    }

    /// <summary>
    /// 第二遍解析表内键约束列列表、主键指针以及物理索引定义。
    /// </summary>
    /// <param name="deferredTables">待绑定键与索引的表元素列表。</param>
    /// <param name="columnByXmlId">列 XML Id 索引。</param>
    /// <param name="keyByXmlId">键 XML Id 索引。</param>
    /// <param name="indexByXmlId">登记可供外键绑定的物理索引。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <param name="diagnostics">诊断集合。</param>
    private static void BindTableKeysAndIndexesPassTwo(
        List<(XElement Element, Table Table)> deferredTables,
        Dictionary<string, Column> columnByXmlId,
        Dictionary<string, TableKey> keyByXmlId,
        Dictionary<string, TableIndex> indexByXmlId,
        string sourceName,
        List<ModelDiagnostic> diagnostics)
    {
        foreach ((XElement tableElem, Table table) in deferredTables)
        {
            // 绑定每个 Key 的有序 Key.Columns
            XElement? keysCol = PdmXmlNamespaces.GetCollection(tableElem, "Keys");
            if (keysCol is not null)
            {
                foreach (XElement keyElem in keysCol.Elements(PdmXmlNamespaces.ObjectNs + "Key"))
                {
                    string? keyXmlId = keyElem.Attribute("Id")?.Value;
                    if (string.IsNullOrWhiteSpace(keyXmlId) || !keyByXmlId.TryGetValue(keyXmlId, out TableKey? key))
                    {
                        continue;
                    }

                    XElement? keyColsElem = PdmXmlNamespaces.GetCollection(keyElem, "Key.Columns");
                    key.IsSourcePlaceholder = keyColsElem == null || !keyColsElem.HasElements;
                    if (keyColsElem is null)
                    {
                        continue;
                    }

                    foreach (XElement colRefElem in keyColsElem.Elements().Where(element =>
                                 element.Name == PdmXmlNamespaces.ObjectNs + "Column" || element.Name == PdmXmlNamespaces.ObjectNs + "Shortcut"))
                    {
                        string? colRef = PdmXmlNamespaces.GetReferenceId(colRefElem);
                        if (!string.IsNullOrWhiteSpace(colRef) && columnByXmlId.TryGetValue(colRef, out Column? col))
                        {
                            key.ColumnIds.Add(col.Id);
                        }
                        else if (!string.IsNullOrWhiteSpace(colRef))
                        {
                            diagnostics.Add(new ModelDiagnostic(
                                "PDM201",
                                DiagnosticSeverity.Error,
                                $"表“{table.Code}”的键“{key.Name}”包含悬空列引用 Ref=\"{colRef}\"。",
                                table.Id,
                                PdmXmlNamespaces.FormatLineLocation(colRefElem, sourceName)));
                        }
                    }
                }
            }

            // 绑定 PrimaryKey 指针
            XElement? pkRefElem = PdmXmlNamespaces.GetObjectReference(tableElem, "PrimaryKey", "Key");
            string? pkRef = PdmXmlNamespaces.GetReferenceId(pkRefElem);
            if (!string.IsNullOrWhiteSpace(pkRef))
            {
                if (keyByXmlId.TryGetValue(pkRef, out TableKey? pk))
                {
                    pk.IsPrimary = true;
                    foreach (string colId in pk.ColumnIds)
                    {
                        Column? pkCol = table.FindColumn(colId);
                        if (pkCol is not null)
                        {
                            pkCol.IsNullable = false;
                        }
                    }
                }
                else
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "PDM201",
                        DiagnosticSeverity.Error,
                        $"表“{table.Code}”的主键引用 Ref=\"{pkRef}\" 不存在（悬空引用）。",
                        table.Id,
                        PdmXmlNamespaces.FormatLineLocation(pkRefElem!, sourceName)));
                }
            }

            // 绑定物理索引（若 PDM 中包含 Indexes 集合）
            XElement? indexesCol = PdmXmlNamespaces.GetCollection(tableElem, "Indexes");
            if (indexesCol is not null)
            {
                foreach (XElement idxElem in indexesCol.Elements(PdmXmlNamespaces.ObjectNs + "Index"))
                {
                    TableIndex idx = new()
                    {
                        Id = PdmXmlNamespaces.GetAttributeText(idxElem, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                        Name = PdmXmlNamespaces.GetAttributeText(idxElem, "Code")
                            ?? PdmXmlNamespaces.GetAttributeText(idxElem, "Name")
                            ?? $"IX_{table.Code}",
                        IsUnique = string.Equals(PdmXmlNamespaces.GetAttributeText(idxElem, "Unique"), "1", StringComparison.Ordinal),
                        Comment = PdmXmlNamespaces.GetAttributeText(idxElem, "Comment") ?? string.Empty
                    };

                    XElement? idxColsElem = PdmXmlNamespaces.GetCollection(idxElem, "IndexColumns");
                    idx.IsSourcePlaceholder = (idxColsElem == null || !idxColsElem.HasElements)
                        && PdmXmlNamespaces.GetCollection(idxElem, "LinkedObject") != null;
                    if (idxColsElem is not null)
                    {
                        foreach (XElement idxColElem in idxColsElem.Elements(PdmXmlNamespaces.ObjectNs + "IndexColumn"))
                        {
                            string? colRef = PdmXmlNamespaces.GetReferenceId(
                                PdmXmlNamespaces.GetObjectReference(idxColElem, "Column", "Column"));
                            bool desc = string.Equals(PdmXmlNamespaces.GetAttributeText(idxColElem, "Ascending"), "0", StringComparison.Ordinal);

                            if (!string.IsNullOrWhiteSpace(colRef) && columnByXmlId.TryGetValue(colRef, out Column? col))
                            {
                                idx.Columns.Add(new IndexColumn
                                {
                                    ColumnId = col.Id,
                                    Direction = desc ? IndexSortDirection.Descending : IndexSortDirection.Ascending
                                });
                            }
                            else
                            {
                                diagnostics.Add(new ModelDiagnostic("PDM201", DiagnosticSeverity.Error,
                                    $"表“{table.Code}”的索引“{idx.Name}”包含无法解析的列引用 Ref=\"{colRef ?? "空"}\"。",
                                    idx.Id, PdmXmlNamespaces.FormatLineLocation(idxColElem, sourceName)));
                            }
                        }
                    }

                    // 源文件检查模型会报告未含列的索引，保留定义供结果窗口定位和用户修正。
                    var linked = PdmXmlNamespaces.GetReferenceId(PdmXmlNamespaces.GetObjectReference(idxElem, "LinkedObject", "Key"));
                    if (linked != null && keyByXmlId.TryGetValue(linked, out var linkedKey) && table.Keys.Contains(linkedKey))
                        idx.LinkedKeyId = linkedKey.Id;
                    table.Indexes.Add(idx);
                    if (idxElem.Attribute("Id")?.Value is { } indexId) indexByXmlId[indexId] = idx;
                }
            }
        }
    }

    /// <summary>
    /// 第二遍解析全部外键的父表、子表、父键以及 <c>ReferenceJoin</c> 列配对引用。
    /// </summary>
    /// <param name="deferredReferences">待绑定的外键清单。</param>
    /// <param name="tableByXmlId">表索引。</param>
    /// <param name="columnByXmlId">列索引。</param>
    /// <param name="keyByXmlId">键索引。</param>
    /// <param name="indexByXmlId">物理索引 XML Id 映射。</param>
    /// <param name="dialect">用于解释实际数据库约束命名规则的源方言。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <param name="diagnostics">诊断集合。</param>
    private static void BindReferencesPassTwo(
        List<(XElement Element, ForeignKey Fk)> deferredReferences,
        Dictionary<string, Table> tableByXmlId,
        Dictionary<string, Column> columnByXmlId,
        Dictionary<string, TableKey> keyByXmlId,
        Dictionary<string, TableIndex> indexByXmlId,
        DatabaseDialectKind dialect,
        string sourceName,
        List<ModelDiagnostic> diagnostics)
    {
        foreach ((XElement refElem, ForeignKey fk) in deferredReferences)
        {
            XElement? parentTableRefElem = PdmXmlNamespaces.GetObjectReference(refElem, "ParentTable", "Table");
            XElement? childTableRefElem = PdmXmlNamespaces.GetObjectReference(refElem, "ChildTable", "Table");
            XElement? parentKeyRefElem = PdmXmlNamespaces.GetObjectReference(refElem, "ParentKey", "Key");

            string? parentTableRef = PdmXmlNamespaces.GetReferenceId(parentTableRefElem);
            string? childTableRef = PdmXmlNamespaces.GetReferenceId(childTableRefElem);
            string? parentKeyRef = PdmXmlNamespaces.GetReferenceId(parentKeyRefElem);

            Table? parentTable = null;
            Table? childTable = null;
            if (!string.IsNullOrWhiteSpace(parentTableRef) && tableByXmlId.TryGetValue(parentTableRef, out parentTable))
            {
                fk.ParentTableId = parentTable.Id;
            }
            else
            {
                diagnostics.Add(new ModelDiagnostic(
                    "PDM201",
                    DiagnosticSeverity.Error,
                    $"外键“{fk.ConstraintName}”的父表引用 Ref=\"{parentTableRef ?? "空"}\" 无法解析（悬空引用）。",
                    fk.Id,
                    PdmXmlNamespaces.FormatLineLocation(parentTableRefElem ?? refElem, sourceName)));
            }

            if (!string.IsNullOrWhiteSpace(childTableRef) && tableByXmlId.TryGetValue(childTableRef, out childTable))
            {
                fk.ChildTableId = childTable.Id;
            }
            else
            {
                diagnostics.Add(new ModelDiagnostic(
                    "PDM201",
                    DiagnosticSeverity.Error,
                    $"外键“{fk.ConstraintName}”的子表引用 Ref=\"{childTableRef ?? "空"}\" 无法解析（悬空引用）。",
                    fk.Id,
                    PdmXmlNamespaces.FormatLineLocation(childTableRefElem ?? refElem, sourceName)));
            }

            if (dialect == DatabaseDialectKind.SqlAnywhere && childTable is not null && parentTable is not null)
            {
                // 引用代码描述模型关系。实际约束名由用户覆盖或由 SQL Anywhere 16 DBMS 模板生成。
                string? explicitName = PdmXmlNamespaces.GetAttributeText(refElem, "ConstraintName");
                fk.ConstraintName = !string.IsNullOrWhiteSpace(explicitName)
                    ? explicitName
                    : $"FK_{FormatDatabaseNamePart(childTable.Code, 8)}_{FormatDatabaseNamePart(fk.ConstraintName, 9)}_{FormatDatabaseNamePart(parentTable.Code, 8)}";
            }

            if (!string.IsNullOrWhiteSpace(parentKeyRef) && keyByXmlId.TryGetValue(parentKeyRef, out TableKey? parentKey))
            {
                fk.TargetKeyId = parentKey.Id;
            }
            else if (!string.IsNullOrWhiteSpace(parentKeyRef))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "PDM201",
                    DiagnosticSeverity.Warning,
                    $"外键“{fk.ConstraintName}”的父键引用 Ref=\"{parentKeyRef}\" 未命中已定义键约束。",
                    fk.Id,
                    PdmXmlNamespaces.FormatLineLocation(parentKeyRefElem ?? refElem, sourceName)));
            }
            else if (PdmXmlNamespaces.GetReferenceId(PdmXmlNamespaces.GetObjectReference(refElem, "ParentIndex", "Index"))
                     is { } indexRef && indexByXmlId.TryGetValue(indexRef, out var index) && index.IsUnique &&
                     parentTable?.Indexes.Contains(index) == true)
            {
                fk.TargetIndexId = index.Id;
            }

            // 解析 Joins/ReferenceJoin 中的父列（Object1）与子列（Object2）配对
            XElement? joinsCol = PdmXmlNamespaces.GetCollection(refElem, "Joins");
            fk.UnmappedReference = joinsCol is null && string.IsNullOrEmpty(parentKeyRef) && fk.TargetIndexId == null;
            if (joinsCol is not null)
            {
                foreach (XElement joinElem in joinsCol.Elements(PdmXmlNamespaces.ObjectNs + "ReferenceJoin"))
                {
                    string? parentColRef = PdmXmlNamespaces.GetReferenceId(PdmXmlNamespaces.GetObjectReference(joinElem, "Object1", "Column"));
                    string? childColRef = PdmXmlNamespaces.GetReferenceId(PdmXmlNamespaces.GetObjectReference(joinElem, "Object2", "Column"));

                    if (!string.IsNullOrWhiteSpace(parentColRef)
                        && !string.IsNullOrWhiteSpace(childColRef)
                        && columnByXmlId.TryGetValue(parentColRef, out Column? parentCol)
                        && columnByXmlId.TryGetValue(childColRef, out Column? childCol))
                    {
                        fk.ColumnPairs.Add(new ForeignKeyColumnPair
                        {
                            ParentColumnId = parentCol.Id,
                            ChildColumnId = childCol.Id
                        });
                    }
                    else
                    {
                        diagnostics.Add(new ModelDiagnostic(
                            "PDM201",
                            DiagnosticSeverity.Error,
                            $"外键“{fk.ConstraintName}”的列配对存在悬空列引用（Object1={parentColRef ?? "空"}, Object2={childColRef ?? "空"}）。",
                            fk.Id,
                            PdmXmlNamespaces.FormatLineLocation(joinElem, sourceName)));
                    }
                }
            }
        }
    }

    /// <summary>
    /// 按 SQL Anywhere 16 DBMS 文件的约束模板提取固定长度的大写名称片段。
    /// </summary>
    /// <param name="name">来源表代码或引用代码。</param>
    /// <param name="maxLength">该片段的模板长度上限。</param>
    /// <returns>用于构造实际约束名称的片段。</returns>
    private static string FormatDatabaseNamePart(string name, int maxLength) => name[..Math.Min(name.Length, maxLength)].ToUpperInvariant();

    /// <summary>
    /// 第二遍解析各物理图纸内的 <c>TableSymbol</c> 与 <c>ReferenceSymbol</c>，并将 坐标系平滑映射至工作台正象限坐标。
    /// </summary>
    /// <param name="deferredDiagrams">图纸与 XML 元素集合。</param>
    /// <param name="tableByXmlId">表索引。</param>
    /// <param name="fkByXmlId">外键索引。</param>
    /// <param name="tableSymbolByXmlId">表符号 XML Id 索引。</param>
    /// <param name="sourceName">源文件名。</param>
    /// <param name="result">导入结果。</param>
    private static void BindDiagramSymbolsPassTwo(
        List<(XElement Element, Diagram Diagram)> deferredDiagrams,
        Dictionary<string, Table> tableByXmlId,
        Dictionary<string, ForeignKey> fkByXmlId,
        Dictionary<string, TableSymbol> tableSymbolByXmlId,
        string sourceName,
        PdmImportResult result)
    {
        foreach ((XElement diagElem, Diagram diagram) in deferredDiagrams)
        {
            XElement? symbolsCol = PdmXmlNamespaces.GetCollection(diagElem, "Symbols");
            if (symbolsCol is null)
            {
                continue;
            }

            Dictionary<string, string> endpoints = new(StringComparer.Ordinal);
            // 先解析 TableSymbol
            List<(TableSymbol Symbol, double RawX, double RawY)> rawSymbols = [];
            int fallbackIndex = 0;

            foreach (XElement symElem in symbolsCol.Elements(PdmXmlNamespaces.ObjectNs + "TableSymbol"))
            {
                string? symXmlId = symElem.Attribute("Id")?.Value;
                string? tableRef = PdmXmlNamespaces.GetReferenceId(PdmXmlNamespaces.GetObjectReference(symElem, "Object", "Table"));

                if (string.IsNullOrWhiteSpace(tableRef) || !tableByXmlId.TryGetValue(tableRef, out Table? table))
                {
                    result.Diagnostics.Add(new ModelDiagnostic(
                        "PDM201",
                        DiagnosticSeverity.Warning,
                        $"图纸“{diagram.Name}”中的 TableSymbol（Id={symXmlId ?? "未知"}）指向不存在的表 Ref=\"{tableRef ?? "空"}\"。",
                        diagram.Id,
                        PdmXmlNamespaces.FormatLineLocation(symElem, sourceName)));
                    continue;
                }

                string? rectText = PdmXmlNamespaces.GetAttributeText(symElem, "Rect");
                (double rawX, double rawY, double width, double height) = ParsePdmRect(rectText, fallbackIndex, table.Columns.Count);
                fallbackIndex++;

                TableSymbol tableSymbol = new()
                {
                    Id = Guid.NewGuid().ToString("N"),
                    TableId = table.Id,
                    Width = width,
                    Height = height,
                    AccentColor = "#1677FF",
                    SourceSymbolId = symXmlId
                };

                rawSymbols.Add((tableSymbol, rawX, rawY));
                diagram.TableSymbols.Add(tableSymbol);
                if (!string.IsNullOrWhiteSpace(symXmlId))
                {
                    tableSymbolByXmlId[symXmlId] = tableSymbol;
                    endpoints[symXmlId] = tableSymbol.Id;
                }
            }

            // 表卡片和连线路径使用同一坐标原点，保留原图的相对路径。
            double minX = 0;
            double minY = 0;
            if (rawSymbols.Count > 0)
            {
                minX = rawSymbols.Min(item => item.RawX);
                minY = rawSymbols.Min(item => item.RawY);
                // 源文件坐标原点须和符号一起平移，否则分页线会随图纸内容的位置错位。
                diagram.PageOrigin = new DiagramPoint(60 - minX, 60 - minY);
                foreach ((TableSymbol sym, double rawX, double rawY) in rawSymbols)
                {
                    sym.X = Math.Round(60 + (rawX - minX), 1);
                    sym.Y = Math.Round(60 + (rawY - minY), 1);
                }
            }

            // 再解析 ReferenceSymbol（依赖已注册的 TableSymbol 映射）
            foreach (XElement refSymElem in symbolsCol.Elements(PdmXmlNamespaces.ObjectNs + "ReferenceSymbol"))
            {
                string? fkRef = PdmXmlNamespaces.GetReferenceId(PdmXmlNamespaces.GetObjectReference(refSymElem, "Object", "Reference"));
                string? sourceSymRef = PdmXmlNamespaces.GetCollection(refSymElem, "SourceSymbol")?.Element(PdmXmlNamespaces.ObjectNs + "TableSymbol")?.Attribute("Ref")?.Value;
                string? destSymRef = PdmXmlNamespaces.GetCollection(refSymElem, "DestinationSymbol")?.Element(PdmXmlNamespaces.ObjectNs + "TableSymbol")?.Attribute("Ref")?.Value;

                if (!string.IsNullOrWhiteSpace(fkRef)
                    && fkByXmlId.TryGetValue(fkRef, out ForeignKey? fk)
                    && !string.IsNullOrWhiteSpace(sourceSymRef)
                    && tableSymbolByXmlId.TryGetValue(sourceSymRef, out TableSymbol? sourceSym)
                    && !string.IsNullOrWhiteSpace(destSymRef)
                    && tableSymbolByXmlId.TryGetValue(destSymRef, out TableSymbol? destSym))
                {
                    (DiagramPoint? sourceAnchor, DiagramPoint? targetAnchor, List<DiagramPoint> bendPoints) = ReadReferencePath(refSymElem, minX, minY);
                    diagram.ForeignKeySymbols.Add(new ForeignKeySymbol
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        ForeignKeyId = fk.Id,
                        SourceTableSymbolId = sourceSym.Id,
                        TargetTableSymbolId = destSym.Id,
                        BendPoints = bendPoints,
                        SourceAnchor = sourceAnchor,
                        TargetAnchor = targetAnchor,
                        ShowLabel = true
                    });
                    if (refSymElem.Attribute("Id") is { } edgeId) endpoints[edgeId.Value] = diagram.ForeignKeySymbols[^1].Id;
                }
                else
                {
                    result.Diagnostics.Add(new ModelDiagnostic(
                        "PDM201",
                        DiagnosticSeverity.Warning,
                        $"图纸“{diagram.Name}”中的 ReferenceSymbol 无法完整解析（Reference={fkRef ?? "空"}, Source={sourceSymRef ?? "空"}, Dest={destSymRef ?? "空"}）。",
                        diagram.Id,
                        PdmXmlNamespaces.FormatLineLocation(refSymElem, sourceName)));
                }
            }

            ErDiagramXml.ReadNotes(symbolsCol.Elements(), diagram, endpoints);
            foreach (XElement otherSym in symbolsCol.Elements())
            {
                if (otherSym.Name == PdmXmlNamespaces.ObjectNs + "NoteLinkSymbol")
                {
                    string Endpoint(string name) => PdmXmlNamespaces.GetCollection(otherSym, name)?
                        .Elements().FirstOrDefault()?.Attribute("Ref")?.Value ?? "";
                    if (endpoints.TryGetValue(Endpoint("SourceSymbol"), out var from) &&
                        endpoints.TryGetValue(Endpoint("DestinationSymbol"), out var to))
                    {
                        diagram.NoteLinks.Add(new NoteLinkSymbol
                        {
                            Id = PdmXmlNamespaces.GetAttributeText(otherSym, "ObjectID") ?? Guid.NewGuid().ToString("N"),
                            SourceId = from, TargetId = to, Label = PdmXmlNamespaces.GetAttributeText(otherSym, "Text") ?? ""
                        });
                        continue;
                    }
                }
                if (otherSym.Name.LocalName != "NoteSymbol" && otherSym.Name.Namespace == PdmXmlNamespaces.ObjectNs
                    && !string.Equals(otherSym.Name.LocalName, "TableSymbol", StringComparison.Ordinal)
                    && !string.Equals(otherSym.Name.LocalName, "ReferenceSymbol", StringComparison.Ordinal))
                {
                    result.Diagnostics.Add(new ModelDiagnostic(
                        "PDM203",
                        DiagnosticSeverity.Info,
                        $"图纸“{diagram.Name}”包含未支持的图形符号类型 <{otherSym.Name.LocalName}>，已忽略渲染。",
                        diagram.Id,
                        PdmXmlNamespaces.FormatLineLocation(otherSym, sourceName)));
                }
            }
        }
    }

    /// <summary>
    /// 读取 PDM 折线路径的起点锚点、终点锚点与中间转折点并转换为画布坐标。
    /// </summary>
    /// <param name="referenceSymbol">包含可选 <c>ListOfPoints</c> 属性的源文件连线符号。</param>
    /// <param name="minX">该图纸卡片在平移前的最小横坐标，单位为逻辑像素。</param>
    /// <param name="minY">该图纸卡片在平移前的最小纵坐标，单位为逻辑像素。</param>
    /// <returns>起点锚点、终点锚点与中间转折点列表。</returns>
    internal static (DiagramPoint? SourceAnchor, DiagramPoint? TargetAnchor, List<DiagramPoint> BendPoints) ReadReferencePath(
        XElement referenceSymbol,
        double minX,
        double minY)
    {
        string? sourcePath = PdmXmlNamespaces.GetAttributeText(referenceSymbol, "ListOfPoints");
        Match path = PdmReferencePathRegex().Match(sourcePath ?? string.Empty);
        CaptureCollection xValues = path.Groups["x"].Captures;
        CaptureCollection yValues = path.Groups["y"].Captures;
        if (xValues.Count < 2 || xValues.Count != yValues.Count)
        {
            return (null, null, []);
        }

        List<DiagramPoint> all = [];
        for (int index = 0; index < xValues.Count; index++)
        {
            if (!double.TryParse(xValues[index].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                || !double.TryParse(yValues[index].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
                || !double.IsFinite(x) || !double.IsFinite(y))
            {
                return (null, null, []);
            }

            all.Add(new DiagramPoint(
                Math.Round(60 + (x * PdmCoordinateScale - minX), 1),
                Math.Round(60 + (-y * PdmCoordinateScale - minY), 1)));
        }

        List<DiagramPoint> bends = all.Count > 2 ? all.GetRange(1, all.Count - 2) : [];
        return (all[0], all[^1], bends);
    }

    /// <summary>
    /// 读取 PDM 折线路径的中间点并转换为卡片所在的画布坐标，连接端点由画布根据当前卡片位置定位。
    /// </summary>
    /// <param name="referenceSymbol">包含可选 <c>ListOfPoints</c> 属性的源文件连线符号。</param>
    /// <param name="minX">该图纸卡片在平移前的最小横坐标，单位为逻辑像素。</param>
    /// <param name="minY">该图纸卡片在平移前的最小纵坐标，单位为逻辑像素。</param>
    /// <returns>有序的中间点；缺少完整路径时为空，由画布自动布线。</returns>
    internal static List<DiagramPoint> ReadReferenceBendPoints(XElement referenceSymbol, double minX, double minY) =>
        ReadReferencePath(referenceSymbol, minX, minY).BendPoints;

    /// <summary>
    /// 将 <c>Rect</c> 字符串（如 <c>((-12000,4000),(-3000,10000))</c>）缩放转换为工作台逻辑像素坐标（Y 轴向下）。
    /// </summary>
    /// <param name="rectText">PDM Rect 属性值。</param>
    /// <param name="fallbackIndex">缺失坐标时的网格兜底序号。</param>
    /// <param name="columnCount">表列数，用于估算卡片高度。</param>
    /// <returns>归一化前的相对 X/Y 以及合理卡片宽高。</returns>
    internal static (double X, double Y, double Width, double Height) ParsePdmRect(string? rectText, int fallbackIndex, int columnCount)
    {
        double defaultHeight = Math.Max(132, 56 + columnCount * 24);
        if (!string.IsNullOrWhiteSpace(rectText))
        {
            Match m = PdmRectRegex().Match(rectText);
            if (m.Success
                && double.TryParse(m.Groups["x1"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double x1)
                && double.TryParse(m.Groups["y1"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double y1)
                && double.TryParse(m.Groups["x2"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double x2)
                && double.TryParse(m.Groups["y2"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double y2))
            {
                // 的 Y 向上为正；与折线路径共用相同比例和轴方向。
                double left = Math.Min(x1, x2) * PdmCoordinateScale;
                double top = -Math.Max(y1, y2) * PdmCoordinateScale;
                double width = Math.Abs(x2 - x1) * PdmCoordinateScale;
                double height = Math.Abs(y2 - y1) * PdmCoordinateScale;
                if (double.IsFinite(left) && double.IsFinite(top) && double.IsFinite(width) && double.IsFinite(height))
                    return (left, top, width > 0 ? width : 250, height > 0 ? height : defaultHeight);
            }
        }

        return ((fallbackIndex % 3) * 300, (fallbackIndex / 3) * 230, 250, defaultHeight);
    }

    /// <summary>
    /// 将 数据类型字符串（如 <c>varchar(64)</c>、<c>numeric(12,2)</c>、<c>int</c>）映射为标准逻辑类型，并标记是否存在映射损失。
    /// </summary>
    /// <param name="rawDataType">PDM 原始数据类型文本。</param>
    /// <param name="xmlLength">PDM 单独记录的 Length 属性。</param>
    /// <param name="xmlPrecision">PDM 单独记录的 Precision 属性。</param>
    /// <param name="dialect">源数据库方言，用于解释省略的数值小数位和时间类型。</param>
    /// <returns>逻辑类型、长度、精度、小数位以及是否发生回退损失的标记。</returns>
    internal static (LogicalDataType Type, int? Length, int? Precision, int? Scale, bool IsLossy) MapPdmDataType(
        string rawDataType,
        int? xmlLength,
        int? xmlPrecision,
        DatabaseDialectKind dialect)
    {
        Match m = PdmTypeRegex().Match(rawDataType.Trim());
        string baseName = m.Success ? (m.Groups["name"].Value + m.Groups["suffix"].Value).Trim().ToUpperInvariant() : rawDataType.Trim().ToUpperInvariant();
        int? p1 = m.Success && int.TryParse(m.Groups["p1"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v1) ? v1 : null;
        int? p2 = m.Success && int.TryParse(m.Groups["p2"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v2) ? v2 : null;

        int? effLen = p1 ?? xmlLength;
        int? effPrec = p1 ?? xmlLength ?? xmlPrecision;
        int? effScale = p2 ?? (p1.HasValue || xmlLength.HasValue ? xmlPrecision : null);
        bool maxLength = string.Equals(m.Groups["p1"].Value, "max", StringComparison.OrdinalIgnoreCase);

        return baseName switch
        {
            "INT" or "INTEGER" => (LogicalDataType.Integer, null, null, null, false),
            "BIGINT" => (LogicalDataType.BigInteger, null, null, null, false),
            "TINYINT" when dialect == DatabaseDialectKind.MySql && effLen == 1 => (LogicalDataType.Boolean, null, null, null, false),
            "SMALLINT" or "TINYINT" => (LogicalDataType.SmallInteger, null, null, null, false),
            "DECIMAL" or "NUMERIC" when dialect == DatabaseDialectKind.SqlAnywhere || (dialect == DatabaseDialectKind.SqlServer && effPrec.HasValue) =>
                (LogicalDataType.Decimal, null, effPrec, effScale ?? (effPrec.HasValue ? 0 : null), false),
            "NUMBER" when dialect == DatabaseDialectKind.Oracle => (LogicalDataType.Decimal, null, effPrec, effScale ?? (effPrec.HasValue ? 0 : null), false),
            "DECIMAL" or "NUMERIC" or "MONEY" or "NUMBER" => (LogicalDataType.Decimal, null, effPrec ?? 18, effScale ?? 2, false),
            "FLOAT" or "DOUBLE" or "DOUBLE PRECISION" or "REAL" or "BINARY_DOUBLE" or "BINARY_FLOAT" => (LogicalDataType.Double, null, null, null, false),
            "BIT" or "BOOL" or "BOOLEAN" => (LogicalDataType.Boolean, null, null, null, false),
            "VARCHAR" or "VARCHAR2" => (LogicalDataType.VarChar, maxLength ? null : effLen ?? 255, null, null, false),
            "NVARCHAR" or "NVARCHAR2" or "VARGRAPHIC" => (LogicalDataType.NVarChar, maxLength ? null : effLen ?? 255, null, null, false),
            "CHAR" or "NCHAR" => (LogicalDataType.Char, effLen ?? 1, null, null, false),
            "TEXT" or "NTEXT" or "CLOB" or "NCLOB" or "LONGTEXT" or "LONG VARCHAR" or "LONG NVARCHAR" => (LogicalDataType.Text, null, null, null, false),
            "DATE" => (LogicalDataType.Date, null, null, null, false),
            "TIME" or "DATETIME" or "DATETIME2" or "SMALLDATETIME" => (LogicalDataType.DateTime, null, null, null, false),
            "TIMESTAMP" or "ROWVERSION" when dialect == DatabaseDialectKind.SqlServer => (LogicalDataType.Binary, 8, null, null, false),
            "TIMESTAMP" or "TIMESTAMP WITHOUT TIME ZONE" when dialect is DatabaseDialectKind.SqlAnywhere or DatabaseDialectKind.PostgreSql
                or DatabaseDialectKind.Oracle or DatabaseDialectKind.SapHana or DatabaseDialectKind.Db2 => (LogicalDataType.DateTime, null, null, null, false),
            "TIMESTAMP" or "TIMESTAMP WITH TIME ZONE" or "TIMESTAMPTZ" or "DATETIMEOFFSET" => (LogicalDataType.Timestamp, null, null, null, false),
            "UNIQUEIDENTIFIER" or "UUID" => (LogicalDataType.Guid, null, null, null, false),
            "BINARY" or "VARBINARY" or "IMAGE" or "BLOB" or "LONG BINARY" or "BYTEA" or "RAW" => (LogicalDataType.Binary, effLen, null, null, false),
            "JSON" or "JSONB" => (LogicalDataType.Json, null, null, null, false),
            _ => (LogicalDataType.NVarChar, effLen ?? 255, null, null, true)
        };
    }

    /// <summary>
    /// 将 的数字型 UpdateConstraint/DeleteConstraint 代码转换为标准引用完整性动作。
    /// </summary>
    /// <param name="rawRule">PDM 规则编码（1=Restrict, 2=Cascade, 3=SetNull, 4=SetDefault）。</param>
    /// <returns>对应的 <see cref="ReferentialAction"/> 枚举值。</returns>
    private static ReferentialAction MapPdmConstraintRule(string? rawRule)
    {
        return rawRule?.Trim() switch
        {
            "1" => ReferentialAction.Restrict,
            "2" => ReferentialAction.Cascade,
            "3" => ReferentialAction.SetNull,
            "4" => ReferentialAction.SetDefault,
            _ => ReferentialAction.NoAction
        };
    }

    /// <summary>
    /// 将可选数字字符串解析为可空整数。
    /// </summary>
    /// <param name="raw">原始数字文本。</param>
    /// <returns>整数值或 <c>null</c>。</returns>
    private static int? ParseOptionalInt(string? raw)
    {
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    /// <summary>
    /// 解析 Rect 矩形对的编译期正则表达式。
    /// </summary>
    /// <returns>正则表达式实例。</returns>
    [GeneratedRegex(@"\(\s*\(\s*(?<x1>-?\d+(?:\.\d+)?)\s*,\s*(?<y1>-?\d+(?:\.\d+)?)\s*\)\s*,\s*\(\s*(?<x2>-?\d+(?:\.\d+)?)\s*,\s*(?<y2>-?\d+(?:\.\d+)?)\s*\)\s*\)")]
    private static partial Regex PdmRectRegex();

    /// <summary>
    /// 匹配完整的 PDM 原始折线点列，依次捕获所有横纵坐标。
    /// </summary>
    /// <returns>接受多个整数或小数坐标对的编译期正则表达式。</returns>
    [GeneratedRegex(@"^\(\s*\(\s*(?<x>-?\d+(?:\.\d+)?)\s*,\s*(?<y>-?\d+(?:\.\d+)?)\s*\)(?:\s*,\s*\(\s*(?<x>-?\d+(?:\.\d+)?)\s*,\s*(?<y>-?\d+(?:\.\d+)?)\s*\))*\s*\)$")]
    private static partial Regex PdmReferencePathRegex();

    /// <summary>
    /// 解析 类型与可选括号参数的编译期正则表达式。
    /// </summary>
    /// <returns>正则表达式实例。</returns>
    [GeneratedRegex(@"^(?<name>[A-Za-z0-9_ ]+?)(?:\s*\(\s*(?<p1>\d+|[Mm][Aa][Xx])(?:\s*,\s*(?<p2>\d+))?\s*\))?(?<suffix> WITH(?:OUT)? TIME ZONE)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PdmTypeRegex();
}
