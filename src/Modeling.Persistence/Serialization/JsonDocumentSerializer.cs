using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Persistence.Serialization;

/// <summary>
/// 带架构版本号（<c>schemaVersion</c>）的 JSON 文档序列化器，加载时执行版本检查、两遍对象索引构建及引用完整性诊断。
/// </summary>
public sealed class JsonDocumentSerializer : IDocumentSerializer
{
    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();
    private static JsonTypeInfo<ModelDocument> DocumentContract =>
        (JsonTypeInfo<ModelDocument>)SerializerOptions.GetTypeInfo(typeof(ModelDocument));

    /// <summary>
    /// 初始化 JSON 文档序列化器实例。
    /// </summary>
    public JsonDocumentSerializer()
    {
    }

    /// <summary>
    /// 将模型文档序列化为格式化、确定性的 JSON 字符串。
    /// </summary>
    /// <param name="document">待序列化的模型文档。</param>
    /// <returns>UTF-8 兼容的格式化 JSON 文本。</returns>
    public string SerializeToJson(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        // 保证写出文档携带当前支持的最新 schemaVersion
        ModelDocument copy = document.Clone();
        if (copy.SchemaVersion <= 0)
        {
            copy.SchemaVersion = ModelDocument.CurrentSchemaVersion;
        }

        return JsonSerializer.Serialize(copy, DocumentContract);
    }

    /// <summary>
    /// 从 JSON 文本加载模型文档，先检测架构版本号，再执行两遍索引构建与引用绑定验证。
    /// </summary>
    /// <param name="json">JSON 源文本。</param>
    /// <returns>包含反序列化结果与版本/引用诊断的加载对象。</returns>
    public DocumentLoadResult DeserializeFromJson(string json)
    {
        DocumentLoadResult result = new();
        if (string.IsNullOrWhiteSpace(json))
        {
            result.Diagnostics.Add(new ModelDiagnostic(
                "PERS000",
                DiagnosticSeverity.Error,
                "模型文件为空，无法反序列化。",
                suggestion: "请选择有效的 JSON 模型文件。"));
            return result;
        }

        try
        {
            // 先预检查 JSON 根节点的 schemaVersion，遇到未来版本时保留诊断且不破坏源文件
            using (JsonDocument rawDoc = JsonDocument.Parse(json))
            {
                if (rawDoc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    result.Diagnostics.Add(new ModelDiagnostic(
                        "PERS001",
                        DiagnosticSeverity.Error,
                        "模型 JSON 根节点不是对象结构。"));
                    return result;
                }

                // 缺版本的旧文件仍可由模型集合识别。任意 JSON 对象不能使用领域默认值冒充新文档。
                var fields = rawDoc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var modelContract = SerializerOptions.GetTypeInfo(typeof(ModelDocument));
                if (!modelContract.Properties.Any(p => typeof(IList).IsAssignableFrom(p.PropertyType) && fields.Contains(p.Name))
                    && !(fields.Contains("displayName") && (fields.Contains("id") || fields.Contains("kind") || fields.Contains("schemaVersion"))))
                {
                    result.Diagnostics.Add(new ModelDiagnostic("PERS007", DiagnosticSeverity.Error,
                        "文件是 JSON，但没有可识别的 Modelyx 模型结构。", location: "$", suggestion: "请选择已保存的模型 JSON 文件。"));
                    return result;
                }

                JsonElement versionElem = rawDoc.RootElement.EnumerateObject()
                    .LastOrDefault(p => p.Name.Equals("schemaVersion", StringComparison.OrdinalIgnoreCase)).Value;
                if (versionElem.ValueKind != JsonValueKind.Undefined
                    && versionElem.ValueKind == JsonValueKind.Number
                    && versionElem.TryGetInt32(out int parsedVersion))
                {
                    if (parsedVersion > ModelDocument.CurrentSchemaVersion)
                    {
                        result.IsFutureSchemaVersion = true;
                        result.Diagnostics.Add(new ModelDiagnostic(
                            "PERS002",
                            DiagnosticSeverity.Warning,
                            $"检测到未来模型版本（schemaVersion={parsedVersion}，当前支持版本={ModelDocument.CurrentSchemaVersion}）。已按兼容模式只读解析已知字段，请勿直接覆盖高版本源文件。",
                            location: "schemaVersion",
                            suggestion: "如需保存修改，请使用“另存为”保留原文件。"));
                    }
                    else if (parsedVersion < ModelDocument.CurrentSchemaVersion)
                    {
                        result.Diagnostics.Add(new ModelDiagnostic(
                            "PERS003",
                            DiagnosticSeverity.Info,
                            $"已将历史版本模型（schemaVersion={parsedVersion}）自动迁移至版本 {ModelDocument.CurrentSchemaVersion}。",
                            location: "schemaVersion"));
                    }
                }
                else if (versionElem.ValueKind == JsonValueKind.Undefined)
                {
                    result.Diagnostics.Add(new ModelDiagnostic(
                        "PERS004",
                        DiagnosticSeverity.Info,
                        $"源 JSON 未显式声明 schemaVersion，已默认迁移为版本 {ModelDocument.CurrentSchemaVersion}。",
                        location: "schemaVersion"));
                }
            }

            ModelDocument? document = JsonSerializer.Deserialize(json, DocumentContract);
            if (document is null)
            {
                result.Diagnostics.Add(new ModelDiagnostic(
                    "PERS005",
                    DiagnosticSeverity.Error,
                    "JSON 反序列化返回空文档对象。"));
                return result;
            }

            // 在工作台克隆、构建索引之前拦下空数组项和重复标识，并报告出错项的 JSON 路径。
            ModelDiagnostic? invalid = CheckObjectCollections(document, SerializerOptions.GetTypeInfo(typeof(ModelDocument)), "$");
            if (invalid is not null)
            {
                result.Diagnostics.Add(invalid);
                return result;
            }
            NormalizeAndVerifyReferences(document, result.Diagnostics);

            if (!result.IsFutureSchemaVersion)
            {
                document.SchemaVersion = ModelDocument.CurrentSchemaVersion;
            }

            result.Document = document;
        }
        catch (JsonException ex)
        {
            result.Diagnostics.Add(new ModelDiagnostic(
                "PERS006",
                DiagnosticSeverity.Error,
                $"JSON 语法解析失败：{ex.Message}",
                location: ex.LineNumber.HasValue ? $"{ex.Path ?? "$"}，第 {ex.LineNumber + 1} 行" : ex.Path,
                suggestion: "请检查模型 JSON 文件是否被外部截断或格式损坏。"));
        }

        return result;
    }

    /// <summary>遍历已知模型契约中的嵌套对象和集合，在索引建立前校验空项与同集合重复的对象标识。</summary>
    /// <param name="instance">已经反序列化的领域对象。</param>
    /// <param name="contract">该对象的 JSON 类型契约。</param>
    /// <param name="path">当前对象的 JSON 路径。</param>
    /// <returns>首个无法安全载入的问题，成功时为空。</returns>
    private static ModelDiagnostic? CheckObjectCollections(object instance, JsonTypeInfo contract, string path)
    {
        foreach (JsonPropertyInfo property in contract.Properties)
        {
            JsonTypeInfo type = SerializerOptions.GetTypeInfo(property.PropertyType);
            if (type.Kind is not (JsonTypeInfoKind.Enumerable or JsonTypeInfoKind.Object)) continue;
            object? value = property.Get?.Invoke(instance);
            if (value is null) continue;
            string memberPath = $"{path}.{property.Name}";
            if (value is not IList list || type.ElementType is null)
            {
                if (CheckObjectCollections(value, type, memberPath) is { } nestedError) return nestedError;
                continue;
            }

            JsonTypeInfo elementContract = SerializerOptions.GetTypeInfo(type.ElementType);
            var id = elementContract.Properties.FirstOrDefault(p => p.Name == "id");
            HashSet<string> ids = new(StringComparer.Ordinal);
            for (int i = 0; i < list.Count; i++)
            {
                object? element = list[i];
                if (element is null)
                    return new("PERS008", DiagnosticSeverity.Error, "模型集合中含有空项。", location: $"{memberPath}[{i}]",
                        suggestion: "请恢复缺失的对象，或移除空项后重新打开文件。");
                if (id?.Get?.Invoke(element) is string stableId && !string.IsNullOrWhiteSpace(stableId) && !ids.Add(stableId))
                    return new("PERS009", DiagnosticSeverity.Error, $"对象标识“{stableId}”在同一集合中重复。",
                        location: $"{memberPath}[{i}].id", suggestion: "请修复重复标识及相应引用后重新打开文件。");
                if (elementContract.Kind == JsonTypeInfoKind.Object
                    && CheckObjectCollections(element, elementContract, $"{memberPath}[{i}]") is { } itemError) return itemError;
            }
        }
        return null;
    }

    /// <summary>
    /// 两遍加载核验：第一遍建立全部表、键、外键和图形符号索引，第二遍检查悬空引用并记录诊断。
    /// </summary>
    /// <param name="document">反序列化后的模型文档。</param>
    /// <param name="diagnostics">诊断收集集合。</param>
    private static void NormalizeAndVerifyReferences(ModelDocument document, List<ModelDiagnostic> diagnostics)
    {
        document.Schemas ??= [];
        document.Domains ??= [];
        document.Tables ??= [];
        document.ForeignKeys ??= [];
        document.Views ??= [];
        document.Triggers ??= [];
        document.StoredProcedures ??= [];
        document.Sequences ??= [];
        document.Synonyms ??= [];
        document.Grants ??= [];
        document.Cubes ??= [];
        document.DataItems ??= [];
        document.ConceptualEntities ??= [];
        document.ConceptualRelationships ??= [];
        document.ConceptualInheritances ??= [];
        document.LogicalEntities ??= [];
        document.LogicalRelationships ??= [];
        document.LogicalInheritances ??= [];
        document.BpmLanes ??= [];
        document.BpmNodes ??= [];
        document.BpmFlows ??= [];
        document.OomClassifiers ??= [];
        document.OomPackages ??= [];
        document.OomRelationships ??= [];
        document.ProjectDocuments ??= [];
        document.ProjectDependencies ??= [];
        document.XsmItems ??= [];
        document.Requirements ??= [];
        document.RequirementTraceLinks ??= [];
        document.EamNodes ??= [];
        document.EamLinks ??= [];
        document.DbmsProfiles ??= [];
        document.Revisions ??= [];
        document.DmmNodes ??= [];
        document.DmmFlows ??= [];
        document.GlossaryTerms ??= [];
        document.MetamodelExtensions ??= [];
        document.CustomTemplates ??= [];
        if (string.IsNullOrWhiteSpace(document.ActiveBranch)) document.ActiveBranch = "main";
        if (string.IsNullOrWhiteSpace(document.CurrentUserRole)) document.CurrentUserRole = "Architect";
        document.Diagrams ??= [];

        // 第一遍：建立稳定对象 ID 索引
        Dictionary<string, Table> tableIndex = new(StringComparer.Ordinal);
        foreach (Table table in document.Tables)
        {
            table.Columns ??= [];
            table.Keys ??= [];
            table.Indexes ??= [];
            table.CheckConstraints ??= [];
            if (string.IsNullOrWhiteSpace(table.Id))
            {
                table.Id = Guid.NewGuid().ToString("N");
            }

            tableIndex[table.Id] = table;
        }

        Dictionary<string, ForeignKey> fkIndex = new(StringComparer.Ordinal);
        foreach (ForeignKey fk in document.ForeignKeys)
        {
            fk.ColumnPairs ??= [];
            if (string.IsNullOrWhiteSpace(fk.Id))
            {
                fk.Id = Guid.NewGuid().ToString("N");
            }

            fkIndex[fk.Id] = fk;
        }

        // 第二遍：核验外键与图纸符号的对象绑定关系
        foreach (ForeignKey fk in document.ForeignKeys)
        {
            if (!tableIndex.ContainsKey(fk.ParentTableId) || !tableIndex.ContainsKey(fk.ChildTableId))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "PERS010",
                    DiagnosticSeverity.Warning,
                    $"加载外键“{fk.ConstraintName}”时发现其父表或子表引用缺失（Parent={fk.ParentTableId}, Child={fk.ChildTableId}）。",
                    fk.Id,
                    fk.ConstraintName));
            }
        }

        if (document.Diagrams.Count == 0)
        {
            document.Diagrams.Add(new Diagram
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "主物理图纸"
            });
        }

        foreach (Diagram diagram in document.Diagrams)
        {
            diagram.TableSymbols ??= [];
            diagram.ForeignKeySymbols ??= [];
            diagram.NodeSymbols ??= [];
            diagram.EdgeSymbols ??= [];
            diagram.Annotations ??= [];
            diagram.NoteLinks ??= [];
            diagram.DisplayPreferences ??= new DiagramDisplayPreferences();
            LegacyUseCaseDiagramReader.Restore(document, diagram);

            HashSet<string> symIndex = new(StringComparer.Ordinal);
            foreach (TableSymbol sym in diagram.TableSymbols)
            {
                symIndex.Add(sym.Id);
                if (!tableIndex.ContainsKey(sym.TableId))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "PERS011",
                        DiagnosticSeverity.Warning,
                        $"图纸“{diagram.Name}”中的表符号（{sym.Id}）指向了缺失表标识（{sym.TableId}）。",
                        diagram.Id,
                        diagram.Name));
                }
            }

            foreach (ForeignKeySymbol fkSym in diagram.ForeignKeySymbols)
            {
                if (!fkIndex.ContainsKey(fkSym.ForeignKeyId)
                    || !symIndex.Contains(fkSym.SourceTableSymbolId)
                    || !symIndex.Contains(fkSym.TargetTableSymbolId))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "PERS012",
                        DiagnosticSeverity.Warning,
                        $"图纸“{diagram.Name}”中的外键连线符号（{fkSym.Id}）存在缺失的绑定引用。",
                        diagram.Id,
                        diagram.Name));
                }
            }
        }
    }

    /// <summary>
    /// 构造统一的 <see cref="JsonSerializerOptions"/> 配置，启用驼峰命名、字符串枚举和缩进输出。
    /// </summary>
    /// <returns>配置完成的 JSON 序列化选项。</returns>
    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(ModelJsonContext.Default.Options);
        options.TypeInfoResolver = ModelJsonContext.Default.WithAddedModifier(contract =>
        {
            foreach (JsonPropertyInfo property in contract.Properties)
            {
                // 旧版文档可能显式写出 null 集合。它们与空集合等价，但数组元素不能为 null。
                if (typeof(IList).IsAssignableFrom(property.PropertyType) && property.Set is { } setter)
                {
                    property.IsSetNullable = true;
                    // 类型已初始化空集合，显式 null 时复用该实例，无需动态创建泛型。
                    property.Set = (owner, value) =>
                    {
                        if (value is not null) setter(owner, value);
                        else if (property.Get?.Invoke(owner) is IList list) list.Clear();
                    };
                }
                else if ((contract.Type == typeof(Diagram) && property.Name == "displayPreferences")
                    || (property.Name == "id" && (contract.Type == typeof(Table) || contract.Type == typeof(ForeignKey))))
                {
                    property.IsSetNullable = true;
                }
            }
        });
        options.MakeReadOnly();
        return options;
    }
}
