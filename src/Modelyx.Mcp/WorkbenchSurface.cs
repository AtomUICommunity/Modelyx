using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Modeling.Workbench.ViewModels;
using ModelContextProtocol;

namespace Modelyx.Mcp;

/// <summary>仅解析工作台视图模型的公开数据绑定与命令。不能调用任意方法、构造任意对象或访问宿主服务。</summary>
internal sealed class WorkbenchSurface(WorkbenchRuntime runtime)
{
    // 可编辑字段取自 UI 双向绑定，凭据、目录、会话、角色和内部状态不进入此清单。
    private static readonly HashSet<string> Inputs = new(StringComparer.Ordinal)
    {
        "ApplyToFolder", "AutoCorrect", "AutomationScriptText", "AvailableAttribute", "AvailableColumn",
        "BottomMargin", "CatalogDialect", "CatalogSchema", "CheckBeforeGeneration", "CheckParameterTab",
        "CheckResultFilter", "Code", "Comment", "CommitMessage", "DefinitionSearch",
        "Detail", "DiagramName", "EditAnnotationFillColor", "EditAnnotationStrokeColor", "EditAnnotationText",
        "EditAnnotationTitle", "EditBpmNodeDescription", "EditBpmNodeLane", "EditBpmNodeName", "EditBpmNodePerformer",
        "EditCdmCode", "EditCdmComment", "EditCdmDisplayName", "EditColumnCode", "EditColumnComment",
        "EditColumnDefaultValue", "EditColumnDisplayName", "EditColumnIdentity", "EditColumnLength", "EditColumnNullable",
        "EditColumnPrecision", "EditColumnScale", "EditColumnType", "EditDbmsFkTemplate", "EditDbmsPkTemplate",
        "EditDbmsProfileName", "EditDbmsTypeMappingsText", "EditGtlTemplateBody", "EditOomComment", "EditOomKind",
        "EditOomName", "EditOomNamespace", "EditTableCode", "EditTableComment", "EditTableDisplayName",
        "EditTableName", "EditTableSchema", "Events", "Expression", "ExternalShortcutLookupInput",
        "FileContents", "FitColumns", "FitRows", "FooterTemplate", "GenerateAsNewModelDocument",
        "GenerationFileName", "GenerationTab", "HasPageRange", "HeaderTemplate", "IncludesAllPages",
        "InlineRenameText", "IsAbstract", "IsDescending", "IsExpanded", "IsMandatory",
        "IsMarked", "IsPrimary", "IsPrimaryIdentifier", "IsRequired", "IsSelected",
        "IsStatic", "LeftMargin", "Length", "LengthText", "LinkNameAndCode",
        "LogicalType", "Mandatory", "ModelGenerationAutoLayout", "ModelGenerationDialect", "ModelGenerationInheritanceModeIndex",
        "ModelGenerationName", "Name", "NamespaceName", "NewBpmFlowIsResource", "NewBpmFlowLabel",
        "NewBpmFlowTarget", "NewBranchName", "NewCdmRelationIsManyToMany", "NewCdmRelationName", "NewCdmRelationTarget",
        "NewCubeCode", "NewCubeName", "NewDataItemCode", "NewDataItemName", "NewExtName",
        "NewExtStereotype", "NewFkConstraintName", "NewFkDeleteAction", "NewFkParentTable", "NewFkUpdateAction",
        "NewGlossaryCode", "NewGlossaryName", "NewGrantPrincipal", "NewGrantPrivileges", "NewGrantTarget",
        "NewIndexIsUnique", "NewIndexSortDirection", "NewModelDialect", "NewModelName", "NewModelSearchQuery",
        "NewModelType", "NewOomAttrName", "NewOomAttrType", "NewOomOpName", "NewOomOpReturnType",
        "NewOomRelKind", "NewOomRelTarget", "NewRequirementCode", "NewRequirementDescription", "NewRequirementOwner",
        "NewRequirementTitle", "NewRevisionAuthor", "NewRevisionLabel", "NewRevisionMessage", "NewSequenceName",
        "NewSynonymName", "NewSynonymTarget", "NewTeamName", "NumberId", "PackageName",
        "PageNumberTemplate", "PaperHeight", "PaperWidth", "PartitionClause", "Performer",
        "PhysicalType", "PostConditionText", "PreConditionText", "Precision", "PreviewTheme",
        "QuickPaletteQuery", "RangeFrom", "RangeTo", "RenameDialogText", "ReuseCandidate",
        "ReuseSearch", "ReuseSource", "ReverseCodeLanguageIndex", "ReverseSourceCodeText", "ReverseSqlInput",
        "RightMargin", "Scale", "ScalePercent", "SearchText", "Selected",
        "SelectedAttribute", "SelectedBottomTabIndex", "SelectedBoundaryHost", "SelectedBrowserTreeNode", "SelectedBuiltinDbmsPreset",
        "SelectedCheckConstraint", "SelectedCheckResult", "SelectedCheckRule", "SelectedChoice", "SelectedCodeLanguage",
        "SelectedColumn", "SelectedColumnItem", "SelectedDataItem", "SelectedDataObject", "SelectedDiagramTab",
        "SelectedDialect", "SelectedDirectoryProject", "SelectedEntity", "SelectedEntry", "SelectedHostedTeam",
        "SelectedIdentifier", "SelectedInitiator", "SelectedInspectorIndex", "SelectedInspectorKey", "SelectedInspectorReference",
        "SelectedItem", "SelectedLane", "SelectedMember", "SelectedModel", "SelectedNewModelCategory",
        "SelectedNewModelTemplate", "SelectedNode", "SelectedPdmTarget", "SelectedQuickPaletteItem", "SelectedReportFormat",
        "SelectedResponder", "SelectedReuseCandidate", "SelectedRevision", "SelectedTab", "SelectedTable",
        "SelectedTrigger", "SelectedTriggerBodySql", "SelectsPages", "ShortcutTargetId", "ShowEntityAttributeCodes",
        "ShowEntityAttributeKeys", "ShowEntityAttributeMandatory", "ShowEntityAttributeNames", "ShowEntityAttributeTypes", "Stereotype",
        "TableInspectorTab", "Tablespace", "Timing", "TopMargin", "Type",
        "TypeName", "Value", "Visibility",
    };

    private static bool IsVm(Type t) => t.Namespace == "Modeling.Workbench.ViewModels";
    private static bool Scalar(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal)
        || t == typeof(DateTime) || t == typeof(DateTimeOffset) || t == typeof(Guid) || t == typeof(TimeSpan);
    private static bool Allowed(Type t) => IsVm(t) || t.Namespace is "Modeling.Workbench.Canvas" or "Modeling.Workbench.Themes"
        or "Modeling.Persistence.Repository.Collaboration" || t.Namespace?.StartsWith("Modeling.Domain.", StringComparison.Ordinal) == true
        || t.Namespace?.StartsWith("Modeling.Application.", StringComparison.Ordinal) == true;

    private bool Visible(PropertyInfo p)
    {
        if (p.GetMethod?.IsPublic != true || p.GetIndexParameters().Length != 0 ||
            p.Name is "Ai" or "Updates" or "GenerationHistoryDirectory" or "Path" or "FilePath" or "ServiceAddress" or "InstallPrompt"
                or "AccessCode" or "InvitationCode" or "NativeModelXml" or "Workspace" or "Editor" or "Owner"
                or "LoadEnterpriseSampleCommand" or "OpenWorkspaceSwsCommand" or "SaveJsonModelCommand" or "SaveAllCommand" or "SaveAndCloseCommand"
                or "ExecuteQuickPaletteItemCommand" or "NewBlankModelCommand" or "DiscardAndCloseCommand" or "ReadLiveCatalogCommand" or "OpenProjectMemberCommand"
                or "LoginCommand" or "AccountLoginCommand" or "RegisterCommand" or "SetupCommand" or "JoinCommand"
                or "AcceptInvitationCommand" or "ConnectCommand" or "ChangeSiteCommand" or "PublishPricingCommand"
            || new[] { "password", "credential", "secret", "token", "connectionstring", "bootstrap", "privatekey" }
                .Any(s => p.Name.Contains(s, StringComparison.OrdinalIgnoreCase))) return false;
        if ((!runtime.Team || !runtime.Desktop) && (p.Name.Contains("Team") || p.PropertyType == typeof(TeamWorkspaceViewModel))) return false;
        if (!runtime.Desktop && p.Name is "OpenJsonModelCommand" or "SaveModelAsCommand" or "OpenProjectDirectoryCommand") return false;
        return true;
    }

    /// <summary>使用从工作台根开始的属性路径，列表按数字下标访问，不支持表达式求值。</summary>
    public object? Resolve(string path)
    {
        string[] parts = path.Split('.');
        if (parts.Length > 12) throw new McpException("路径过深。");
        object? node = parts[0] switch
        {
            "active" => runtime.Active,
            "workspace" => runtime.Workspace,
            "team" when runtime.Desktop && runtime.Team => runtime.Workspace.Team,
            _ => throw new McpException("仅支持 active、workspace 或已授权的 team。")
        };
        foreach (string key in parts.Skip(1))
        {
            if (node is IList list && int.TryParse(key, out int i) && i >= 0 && i < list.Count) node = list[i];
            else if (node != null && Allowed(node.GetType()) && WorkbenchCatalog.Find(node.GetType(), key) is { } p && Visible(p)
                && !typeof(ICommand).IsAssignableFrom(p.PropertyType)) node = p.GetValue(node);
            else throw new McpException("属性不存在、当前不可用或未授权。");
        }
        return node;
    }

    private static Type? Argument(Type command) => command.IsGenericType
        && typeof(ICommand).IsAssignableFrom(command) ? command.GenericTypeArguments[0] : null;

    private static JsonNode? DescribeValue(object? value) => value switch
    {
        null => null,
        Enum e => e.ToString(),
        string s => s.Length <= 4000 ? s : s[..4000] + "…",
        IList list => new JsonObject { ["count"] = list.Count },
        _ when Scalar(value.GetType()) && McpJsonContext.Default.GetTypeInfo(value.GetType()) is { } info =>
            JsonSerializer.SerializeToNode(value, info),
        _ => new JsonObject { ["type"] = value.GetType().Name }
    };

    /// <summary>只列出公开绑定的命令。跨窗口、授权设置与登录相关类型不会加入目录。</summary>
    public JsonObject Commands(string filter, int offset, int limit)
    {
        var commands = WorkbenchCatalog.Types
            .Where(t => IsVm(t) && t.IsPublic && t != typeof(DesktopMcpViewModel) && t != typeof(DesktopUpdateViewModel)
                && (t != typeof(TeamWorkspaceViewModel) || runtime.Team && runtime.Desktop))
            .SelectMany(t => WorkbenchCatalog.Properties(t)
                .Where(p => typeof(ICommand).IsAssignableFrom(p.PropertyType) && Visible(p))
                .Select(p => new { owner = t.Name, name = p.Name, parameter = Argument(p.PropertyType)?.Name }))
            .Where(item => (item.owner + "." + item.name).Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.owner).ThenBy(item => item.name).ToList();
        return new JsonObject
        {
            ["executable"] = runtime.Edit, ["total"] = commands.Count,
            ["items"] = new JsonArray(commands.Skip(offset).Take(limit).Select(item => new JsonObject
            {
                ["owner"] = item.owner, ["name"] = item.name, ["parameter"] = item.parameter
            }).ToArray())
        };
    }

    private bool Writable(object owner, PropertyInfo p) => runtime.Edit && IsVm(owner.GetType())
        && p.SetMethod?.IsPublic == true && Visible(p)
        && (Inputs.Contains(p.Name) || p.Name == "DefaultValue" && owner is ConceptualAttributeDraftViewModel or LogicalAttributeDraftViewModel);

    /// <summary>逐层查看命令参数、选项、下标和属性，不递归序列化窗口或服务实例。</summary>
    public JsonNode? Inspect(string path, string filter, int offset, int limit)
    {
        var node = Resolve(path);
        if (node is null || Scalar(node.GetType())) return DescribeValue(node);
        if (node is IList list)
            return new JsonObject
            {
                ["count"] = list.Count,
                ["items"] = new JsonArray(list.Cast<object?>().Skip(offset).Take(limit)
                    .Select((value, i) => new JsonObject { ["index"] = i + offset, ["value"] = Summary(value) }).ToArray())
            };
        if (!Allowed(node.GetType())) throw new McpException("此类型不属于公开工作台数据。");
        var properties = WorkbenchCatalog.Properties(node.GetType())
            .Where(p => Visible(p) && p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Name).ToArray();
        return new JsonObject { ["type"] = node.GetType().Name, ["total"] = properties.Length,
            ["items"] = new JsonArray(properties.Skip(offset).Take(limit).Select(p =>
            {
                bool command = typeof(ICommand).IsAssignableFrom(p.PropertyType);
                var type = command ? Argument(p.PropertyType) : Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
                return new JsonObject
                {
                    ["name"] = p.Name, ["command"] = command,
                    ["editable"] = command ? runtime.Edit : Writable(node, p),
                    ["type"] = type?.Name,
                    ["options"] = type?.IsEnum == true ? Strings(Enum.GetNames(type)) : null,
                    ["fields"] = type?.Namespace == "Modeling.Workbench.Canvas"
                        ? Strings(WorkbenchCatalog.Properties(type).Select(f => f.Name)) : null,
                    ["value"] = command ? null : DescribeValue(p.GetValue(node))
                };
            }).ToArray()) };
    }

    private static JsonArray Strings(IEnumerable<string> values) =>
        new(values.Select(s => JsonValue.Create(s)).ToArray());

    private JsonNode? Summary(object? value)
    {
        if (value is null || !Allowed(value.GetType())) return DescribeValue(value);
        return new JsonObject(WorkbenchCatalog.Properties(value.GetType()).Where(p => Visible(p) && p.Name is "Id" or "Name" or "Code" or "Title"
            or "DisplayName" or "Label" or "DocumentTabBadgeTitle" or "Summary" or "IsSelected" or "SymbolId" or "Version"
            or "UserName" or "ModelObjectId" or "TableId" or "ObjectId" or "Category" or "Description")
            .Select(p => KeyValuePair.Create(p.Name, DescribeValue(p.GetValue(value)))));
    }

    /// <summary>选择类的参数必须引用现有工作台对象，只有标量、画布请求和 ID 列表可以从 JSON 构造。</summary>
    private object? Input(Type? type, JsonNode? value)
    {
        if (value is null)
        {
            if (type is { IsValueType: true } && Nullable.GetUnderlyingType(type) is null)
                throw new McpException("缺少必要参数。");
            return null;
        }
        if (type is null) throw new McpException("此命令不接受参数。");
        if (value is JsonObject reference && reference["ref"] is { } key)
        {
            var resolved = Resolve(key.GetValue<string>());
            if (resolved != null && type.IsInstanceOfType(resolved)) return resolved;
            throw new McpException("引用对象类型不匹配。");
        }
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (!Scalar(type) && type.Namespace != "Modeling.Workbench.Canvas" && type != typeof(IReadOnlyList<string>))
            throw new McpException("请用 ref 指定已有的工作台对象。");
        if (type.IsEnum)
        {
            if (Enum.TryParse(type, value.GetValue<string>(), true, out var parsed) && Enum.IsDefined(type, parsed!))
                return parsed;
            throw new McpException("枚举值无效。");
        }
        return value.Deserialize(McpJsonContext.Default.GetTypeInfo(type)
            ?? throw new McpException("未登记此输入类型，请用 ref 选择已有对象。"));
    }

    public void Set(string path, string name, JsonNode? value)
    {
        var node = Resolve(path);
        if (node is null || WorkbenchCatalog.Find(node.GetType(), name) is not { } p || !Writable(node, p))
            throw new McpException("此属性不可编辑。");
        p.SetValue(node, Input(p.PropertyType, value));
    }

    public async Task ExecuteAsync(string path, string command, JsonNode? value)
    {
        object? node = Resolve(path);
        if (node is null || !IsVm(node.GetType()) || WorkbenchCatalog.Find(node.GetType(), command) is not { } p ||
            !Visible(p) || !typeof(ICommand).IsAssignableFrom(p.PropertyType) || p.GetValue(node) is not ICommand action)
            throw new McpException("命令不可用或需在本机界面手动完成。");
        if (node is WorkbenchViewModel editor && editor != runtime.Active && command != "ActivateDocumentCommand")
            throw new McpException("请先切换到目标文档并重新确认版本。");
        object? parameter = Input(Argument(p.PropertyType), value);
        if (!action.CanExecute(parameter)) throw new McpException("当前状态不允许此操作。");
        if (action is IAsyncRelayCommand asyncAction) await asyncAction.ExecuteAsync(parameter);
        else action.Execute(parameter);
    }
}
