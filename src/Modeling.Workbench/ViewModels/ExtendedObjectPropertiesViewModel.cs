using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using System.Xml;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Sessions;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.EnterpriseArchitecture;
using Modeling.Domain.Physical;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Requirements;
using Modeling.Domain.Shared;
using Modeling.Domain.XmlSchema;

namespace Modeling.Workbench.ViewModels;

/// <summary>对 XSM、EAM、DMM、需求、项目文档或数据库视图执行真实属性编辑。</summary>
public sealed partial class ExtendedObjectPropertiesViewModel : ObservableObject
{
    private readonly DocumentSession _session;
    private readonly Action _close;
    private readonly string _category;
    private readonly string _id;
    private object? _source;

    /// <summary>以类别及稳定标识定位对象，无法定位时显示可关闭的错误。</summary>
    public ExtendedObjectPropertiesViewModel(DocumentSession session, string category, string id, Action close)
    {
        _session = session;
        _category = category;
        _id = id;
        _close = close;
        Load();
    }

    /// <summary>页面标题包含当前对象类型和已应用名称。</summary>
    [ObservableProperty] private string _title = "对象属性";
    /// <summary>当前对象实际具有的可编辑字段。</summary>
    public ObservableCollection<ExtendedObjectFieldViewModel> Fields { get; } = [];

    /// <summary>当前对象中的单行与下拉选择字段（供双栏紧凑卡片排布）。</summary>
    public IReadOnlyList<ExtendedObjectFieldViewModel> CompactFields => Fields.Where(f => !f.IsMultiline).ToArray();

    /// <summary>当前对象中的多行文本字段（如注释与 SQL 说明，全宽展示）。</summary>
    public IReadOnlyList<ExtendedObjectFieldViewModel> MultilineFields => Fields.Where(f => f.IsMultiline).ToArray();
    /// <summary>失败时保留输入，允许重新应用。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasError))] private string _errorText = "";
    /// <summary>是否显示错误。</summary>
    public bool HasError => ErrorText.Length > 0;
    /// <summary>取得字段草稿，字段键使用领域属性名称。</summary>
    public ExtendedObjectFieldViewModel FindField(string key) => Fields.First(f => f.Key == key);
    private string Text(string key) => (FindField(key).Value ?? "").Trim();
    private string Raw(string key) => FindField(key).Value ?? "";
    private string? Ref(string key) => string.IsNullOrEmpty(Text(key)) ? null : Text(key);
    private void Add(string key, string label, string? value, bool multiline = false, IEnumerable<ModelPropertyChoice>? choices = null)
    {
        var field = new ExtendedObjectFieldViewModel(key, label, value, multiline, choices);
        field.PropertyChanged += FieldChanged;
        Fields.Add(field);
    }
    private void FieldChanged(object? sender, PropertyChangedEventArgs args)
    {
        ApplyCommand.NotifyCanExecuteChanged();
        if (IsRelation)
        {
            RefreshRelationPreviewBadges();
        }
    }
    private static IEnumerable<ModelPropertyChoice> EnumChoices<T>() where T : struct, Enum =>
        Enum.GetNames<T>().Select(k => new ModelPropertyChoice(k, k));
    private static IEnumerable<ModelPropertyChoice> TextChoices(params string[] values) =>
        values.Select(v => new ModelPropertyChoice(v, v));

    private object? Find(ModelDocument doc) => _category switch
    {
        "ModelRelation" => ModelRelationEditor.Find(doc, _id),
        "BpmParticipant" => doc.BpmLanes.FirstOrDefault(l => l.Id == _id),
        "XsmItem" => doc.XsmItems.FirstOrDefault(i => i.Id == _id),
        "EamNode" => doc.EamNodes.FirstOrDefault(i => i.Id == _id),
        "DmmNode" => doc.DmmNodes.FirstOrDefault(i => i.Id == _id),
        "Requirement" => doc.Requirements.FirstOrDefault(i => i.Id == _id),
        "ProjectDocument" => doc.ProjectDocuments.FirstOrDefault(i => i.Id == _id),
        "DatabaseView" => doc.Views.FirstOrDefault(i => i.Id == _id),
        "StoredProcedure" => doc.StoredProcedures.FirstOrDefault(i => i.Id == _id),
        _ => null
    };

    /// <summary>需求的追溯可选项使用检查模型的对象目录，并加入扩展模型与逻辑实体。</summary>
    private IEnumerable<ModelPropertyChoice> TraceChoices(ModelDocument doc)
    {
        yield return new(null, "（无）");
        foreach (var o in CheckModelCatalog.Objects(doc)) yield return new(o.Id, o.Description);
        foreach (var o in doc.LogicalEntities) yield return new(o.Id, $"逻辑实体 · {o.DisplayName}");
        foreach (var o in doc.XsmItems) yield return new(o.Id, $"XML · {o.Name}");
        foreach (var o in doc.EamNodes) yield return new(o.Id, $"架构 · {o.Name}");
        foreach (var o in doc.DmmNodes) yield return new(o.Id, $"数据移动 · {o.Name}");
        foreach (var o in doc.ProjectDocuments) yield return new(o.Id, $"项目文档 · {o.Name}");
        foreach (var o in doc.Requirements.Where(r => r.Id != _id)) yield return new(o.Id, $"需求 · {o.Code}");
    }

    private void Load()
    {
        foreach (var old in Fields) old.PropertyChanged -= FieldChanged;
        Fields.Clear();
        var doc = _session.Document;
        _source = Find(doc);
        if (_category == "ModelRelation" && _source != null)
        {
            LoadRelation(doc, _source);
            OnPropertyChanged(nameof(CompactFields));
            OnPropertyChanged(nameof(MultilineFields));
            ApplyCommand.NotifyCanExecuteChanged();
            return;
        }
        switch (_source)
        {
            case BpmLane lane: LoadParticipant(doc, lane); break;
            case XsmItem x:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("XML 模式对象"), x.DisplayLabel);
                Add("Name", "名称", x.Name);
                Add("Code", "代码", x.Code);
                Add("Kind", "类别", x.Kind.ToString(), choices: (doc.NativeModelXml == null ? Enum.GetValues<XsmNodeKind>() : new[] { x.Kind })
                    .Select(k => new ModelPropertyChoice(k.ToString(), XsmKindName(k))));
                Add("DataType", "数据类型", x.DataType);
                Add("ParentId", "父对象", x.ParentId, choices: new[] { new ModelPropertyChoice(null, "（顶层）") }.Concat(
                    doc.XsmItems.Where(o => o.Id != x.Id && (CanContainXsm(o.Kind, x.Kind) || o.Id == x.ParentId))
                        .Select(o => new ModelPropertyChoice(o.Id, o.DisplayLabel))));
                AddXsmReferenceFields(doc, x);
                Add("MinOccurs", "最少出现次数", x.MinOccurs);
                Add("MaxOccurs", "最多出现次数", x.MaxOccurs);
                Add("Comment", "注释", x.Comment, true);
                break;
            case EamNode e:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("企业架构对象"), e.Name);
                Add("Name", "名称", e.Name);
                Add("Code", "代码", e.Code);
                if (e.NativeType != null)
                    Add("NativeType", "原生对象类别", e.NativeType, choices: TextChoices(e.NativeType));
                if (e.NativeType == "Person")
                {
                    Add("ManagerId", "直接经理", e.ManagerId, choices: EamChoices(doc, "Person", e.Id));
                    Add("OrganizationUnitId", "所属组织单元", e.OrganizationUnitId, choices: EamChoices(doc, "OrganizationUnit", e.Id));
                }
                if (e.NativeType == "OrganizationUnit")
                    Add("OwnerId", "上级组织", e.OwnerId, choices: EamChoices(doc, "OrganizationUnit", e.Id));
                Add("Layer", "架构层", e.Layer.ToString(), choices: EnumChoices<EamLayerKind>());
                Add("Stereotype", "构造型", e.Stereotype);
                Add("Description", "职责说明", e.Description, true);
                break;
            case DmmNode d:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("数据移动节点"), d.Name);
                Add("Name", "名称", d.Name);
                Add("NodeKind", "类别", d.NodeKind, choices: TextChoices("Source", "Transform", "Target"));
                Add("TransformationRule", "转换规则或来源说明", d.TransformationRule, true);
                break;
            case RequirementItem r:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("需求"), r.Code);
                Add("Title", "名称", r.Title);
                Add("Code", "编号", r.Code);
                if (doc.Kind == ModelKind.Requirements)
                {
                    Add("Priority", "优先级", r.Priority);
                    Add("Status", "状态", r.Status);
                    Add("Risk", "风险", r.Risk);
                }
                else
                {
                    Add("Priority", "优先级", r.Priority, choices: TextChoices("高", "中", "低"));
                    Add("Status", "状态", r.Status, choices: TextChoices("草稿", "已评审", "已实现", "已验收"));
                    Add("LinkedModelObjectId", "追溯对象", r.LinkedModelObjectId, choices: TraceChoices(doc));
                }
                Add("Owner", "负责人", r.Owner);
                Add("Description", "需求描述", r.Description, true);
                break;
            case ProjectDocumentItem p:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("项目文档"), p.Name);
                Add("Name", "名称", p.Name);
                Add("Location", "文件位置", p.Location);
                Add("Kind", "模型类型", p.Kind.ToString(), choices: EnumChoices<ModelKind>());
                break;
            case DatabaseView v:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("数据库视图"), v.DisplayName);
                Add("DisplayName", "名称", v.DisplayName);
                Add("Code", "代码", v.Code);
                Add("Schema", "所有者", v.Schema);
                Add("SqlQuery", "查询语句", v.SqlQuery, true);
                Add("Comment", "注释", v.Comment, true);
                break;
            case StoredProcedure procedure:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("存储过程"), procedure.NativeDisplayName ?? procedure.Name);
                Add("Name", "代码", procedure.Name);
                Add("Schema", "所有者", procedure.Schema);
                if (procedure.NativeDefinition != null)
                    Add("NativeDefinition", "原生 SQL 定义", procedure.NativeDefinition, true);
                else
                {
                    Add("ParametersSignature", "参数", procedure.ParametersSignature);
                    Add("BodySql", "SQL 主体", procedure.BodySql, true);
                }
                Add("Comment", "注释", procedure.Comment, true);
                break;
            default:
                ErrorText = "找不到要编辑的模型对象，请关闭窗口后重新选择。";
                break;
        }
        OnPropertyChanged(nameof(CompactFields));
        OnPropertyChanged(nameof(MultilineFields));
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>检查字段的约束、同一作用域名称以及跨对象引用。</summary>
    private string? Validate(ModelDocument doc)
    {
        foreach (var f in Fields)
        {
            if (f.IsChoice && f.Choices!.All(c => (c.Id ?? "") != f.Value)) return $"“{f.Label}”的选择无效。";
            if (_category is not ("ModelRelation" or "XsmItem") && (f.Key is "Name" or "Code" or "DisplayName" or "Title") && string.IsNullOrWhiteSpace(f.Value))
                return $"“{f.Label}”不能为空。";
        }
        if (_category == "ModelRelation") return ValidateRelation(doc);
        static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        switch (_source)
        {
            case BpmLane lane: return ValidateParticipant(doc, lane);
            case XsmItem x: return ValidateXsm(doc, x);
            case EamNode e:
                string? owner = e.NativeType == "OrganizationUnit" ? Ref("OwnerId") : e.OwnerId;
                if (doc.EamNodes.Any(other => other.Id != e.Id && other.NativeType == e.NativeType && other.OwnerId == owner && Same(other.Code, Text("Code"))))
                    return "同一上级下的同类架构对象代码重复。";
                if (e.NativeType == "OrganizationUnit" && EamCycle(doc, e.Id, owner, false)) return "上级组织不能形成循环。";
                if (e.NativeType == "Person" && EamCycle(doc, e.Id, Ref("ManagerId"), true)) return "人员与经理不能形成循环。";
                break;
            case DmmNode when string.IsNullOrWhiteSpace(Text("NodeKind")): return "数据移动节点需要指定类别。";
            case RequirementItem when doc.Requirements.Any(r => r.Id != _id && Same(r.Code, Text("Code"))): return "需求编号重复。";
            case RequirementItem when doc.Kind == ModelKind.Requirements:
                if (FindField("Priority").IsChanged && Text("Priority").Length > 0 &&
                    !decimal.TryParse(Text("Priority"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _))
                    return "需求优先级必须是非负数。";
                foreach (var key in new[] { "Status", "Risk" })
                    if (FindField(key).IsChanged && Text(key).Length > 0 && !int.TryParse(Text(key), out _))
                        return $"“{FindField(key).Label}”必须是整数。";
                break;
            case RequirementItem when string.IsNullOrWhiteSpace(Text("Status")) || string.IsNullOrWhiteSpace(Text("Priority")): return "请选择需求状态和优先级。";
            case ProjectDocumentItem when string.IsNullOrWhiteSpace(Text("Location")): return "项目文档的文件位置不能为空。";
            case ProjectDocumentItem when doc.ProjectDocuments.Any(p => p.Id != _id && p.Location.Replace('\\','/') == Text("Location").Replace('\\','/')):
                return "项目内已存在相同文件位置的文档。";
            case DatabaseView when string.IsNullOrWhiteSpace(Text("SqlQuery")): return "视图的查询语句不能为空。";
            case DatabaseView when doc.Views.Any(v => v.Id != _id && Same(v.Schema, Text("Schema")) && Same(v.Code, Text("Code"))) ||
                                   doc.Tables.Any(t => Same(t.Schema, Text("Schema")) && Same(t.Code, Text("Code"))):
                return "该所有者下已存在同代码的表或视图。";
        }
        return null;
    }

    private string? ValidateXsm(ModelDocument doc, XsmItem source)
    {
        string name = Text("Name"), type = Text("DataType");
        var kind = Enum.Parse<XsmNodeKind>(Text("Kind"));
        try
        {
            if (name.Length != 0) XmlConvert.VerifyNCName(name);
            else if (kind is XsmNodeKind.Element or XsmNodeKind.Attribute or XsmNodeKind.Group or XsmNodeKind.AttributeGroup &&
                     !Fields.Any(f => f.Key is "ReferenceName" or "ReferenceId" && !string.IsNullOrWhiteSpace(f.Value)))
                return "XML 声明必须指定名称或引用名称。";
            else if (kind is XsmNodeKind.SimpleType or XsmNodeKind.ComplexType && Ref("ParentId") == null)
                return "顶层 XML 类型必须命名。";
            if (type.Length != 0)
            {
                string[] parts = type.Split(':');
                if (parts.Length > 2 || parts.Any(p => p.Length == 0)) return "XML 数据类型必须是有效的限定名。";
                foreach (string part in parts) XmlConvert.VerifyNCName(part);
            }
        }
        catch (XmlException) { return "XML 名称或数据类型不是有效的名称。"; }
        string? parentId = Ref("ParentId");
        bool referencedType = source.ParentId is null && (source.Kind is XsmNodeKind.ComplexType or XsmNodeKind.SimpleType)
            && doc.XsmItems.Any(other => other.Id != source.Id && (other.DataType == source.Name || other.DataType == "tns:" + source.Name));
        if (referencedType && (parentId != null || kind is not (XsmNodeKind.ComplexType or XsmNodeKind.SimpleType)))
            return "此全局 XML 类型仍被其他对象引用，请先修改这些对象的数据类型。";
        if (name.Length > 0 && (name != source.Name || kind != source.Kind || parentId != source.ParentId) &&
            doc.XsmItems.Any(o => o.Id != _id && o.ParentId == parentId && o.Name == name &&
            (o.Kind == kind || (o.Kind is XsmNodeKind.ComplexType or XsmNodeKind.SimpleType) && (kind is XsmNodeKind.ComplexType or XsmNodeKind.SimpleType))))
            return "同一父对象下已存在同名的 XML 定义。";
        if (kind != source.Kind && doc.XsmItems.Any(o => o.ParentId == _id && !CanContainXsm(kind, o.Kind)))
            return "新类别不能包含当前对象的子项。";
        HashSet<string> visited = [source.Id];
        for (string? ancestor = parentId; ancestor != null;)
        {
            if (!visited.Add(ancestor)) return "XML 父对象不能形成循环。";
            var parent = doc.XsmItems.FirstOrDefault(o => o.Id == ancestor);
            if (parent == null || ancestor == parentId && parentId != source.ParentId && !CanContainXsm(parent.Kind, kind)) return "XML 父对象无效。";
            ancestor = parent.ParentId;
        }
        if (!BigInteger.TryParse(Text("MinOccurs"), NumberStyles.None, CultureInfo.InvariantCulture, out var min))
            return "最少出现次数须为非负整数。";
        string maximum = Text("MaxOccurs");
        if (maximum != "unbounded" && (!BigInteger.TryParse(maximum, NumberStyles.None, CultureInfo.InvariantCulture, out var max) || max < min))
            return "最多出现次数不得小于最少出现次数，也可填写 unbounded。";
        if (kind == XsmNodeKind.Attribute && (min > 1 || maximum != "1")) return "XML 属性的最少出现次数只能为 0 或 1，最多为 1。";
        return ValidateXsmReferences(doc, source);
    }

    private bool HasChanges() => _source != null && (GenerationChanged || Fields.Any(f => f.IsChanged));
    /// <summary>应用草稿并保持窗口。</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))] private void Apply() => TryApply();
    /// <summary>确认并关闭窗口，失败时显示错误。</summary>
    [RelayCommand] private void Accept() { if (TryApply()) _close(); }
    /// <summary>取消上次应用后的编辑。</summary>
    [RelayCommand] private void Cancel() => _close();
    private bool TryApply()
    {
        if (!HasChanges()) return true;
        if (!ReferenceEquals(_source, Find(_session.Document))) { ErrorText = "模型对象已在其他操作中改变，请取消并重新打开。"; return false; }
        ErrorText = Validate(_session.Document) ?? "";
        if (HasError) return false;
        try
        {
            _session.ExecuteEdit($"编辑{Title}", doc => Update(doc, Find(doc)!));
            Load();
            return true;
        }
        catch (InvalidOperationException ex) { ErrorText = ex.Message; return false; }
    }

    /// <summary>只写入当前类别的真实字段，并在同一撤销步骤中同步图元形状和 XSM 类型引用。</summary>
    private void Update(ModelDocument doc, object target)
    {
        if (_category == "ModelRelation")
        {
            UpdateRelation(doc, target);
            ModelRelationEditor.RefreshSymbols(doc, _id, _source!, target);
            return;
        }
        switch (target)
        {
            case BpmLane lane: UpdateParticipant(lane); break;
            case XsmItem x:
                string oldName = x.Name;
                if (oldName.Length > 0 && x.ParentId == null && oldName != Text("Name"))
                {
                    foreach (var linked in doc.XsmItems.Where(i => i.Id != x.Id))
                    {
                        if (linked.TypeId == x.Id || x.Kind is XsmNodeKind.ComplexType or XsmNodeKind.SimpleType &&
                            (linked.DataType == oldName || linked.DataType == "tns:" + oldName))
                            linked.DataType = RenameQName(linked.DataType, Text("Name"));
                        if (linked.ReferenceId == x.Id) linked.ReferenceName = RenameQName(linked.ReferenceName ?? "", Text("Name"));
                    }
                }
                x.Name = Text("Name");
                if (FindField("Code").IsChanged) x.Code = Ref("Code");
                x.Kind = Enum.Parse<XsmNodeKind>(Text("Kind"));
                x.DataType = Text("DataType");
                x.MinOccurs = Text("MinOccurs");
                x.MaxOccurs = Text("MaxOccurs");
                x.ParentId = Ref("ParentId");
                x.Comment = Raw("Comment");
                SaveXsmReferences(doc, x);
                if (FindField("Kind").IsChanged) UpdateSymbols(doc, XsmNativeSymbol(x.Kind));
                break;
            case EamNode e:
                e.Name = Text("Name");
                if (e.NativeType == "OrganizationUnit") e.OwnerId = Ref("OwnerId");
                if (e.NativeType == "Person")
                {
                    e.ManagerId = Ref("ManagerId");
                    e.OrganizationUnitId = Ref("OrganizationUnitId");
                }
                e.Code = Text("Code");
                e.Stereotype = Text("Stereotype");
                e.Layer = Enum.Parse<EamLayerKind>(Text("Layer"));
                e.Description = Raw("Description");
                break;
            case DmmNode d:
                d.Name = Text("Name");
                d.NodeKind = Text("NodeKind");
                d.TransformationRule = Raw("TransformationRule");
                if (FindField("NodeKind").IsChanged) UpdateSymbols(doc, d.NodeKind switch
                    { "Source" => DiagramSymbolKind.DmmSource, "Target" => DiagramSymbolKind.DmmTarget, _ => DiagramSymbolKind.DmmTransform });
                break;
            case RequirementItem r:
                r.Title = Text("Title");
                r.Code = Text("Code");
                r.Priority = Text("Priority");
                r.Status = Text("Status");
                r.Owner = Text("Owner");
                if (doc.Kind == ModelKind.Requirements) r.Risk = Text("Risk");
                else r.LinkedModelObjectId = Ref("LinkedModelObjectId");
                r.Description = Raw("Description");
                break;
            case ProjectDocumentItem p:
                p.Name = Text("Name");
                p.Location = Text("Location");
                p.Kind = Enum.Parse<ModelKind>(Text("Kind"));
                break;
            case DatabaseView v:
                v.DisplayName = Text("DisplayName");
                v.Code = Text("Code");
                v.Schema = Text("Schema");
                v.SqlQuery = Raw("SqlQuery");
                v.Comment = Raw("Comment");
                if (v.Schema.Length > 0 && !doc.Schemas.Contains(v.Schema, StringComparer.OrdinalIgnoreCase)) doc.Schemas.Add(v.Schema);
                break;
            case StoredProcedure procedure:
                procedure.Name = Text("Name");
                procedure.Schema = Text("Schema");
                if (procedure.NativeDefinition != null) procedure.NativeDefinition = Raw("NativeDefinition");
                else
                {
                    procedure.ParametersSignature = Raw("ParametersSignature");
                    procedure.BodySql = Raw("BodySql");
                }
                procedure.Comment = Raw("Comment");
                break;
        }
    }

    private void UpdateSymbols(ModelDocument doc, DiagramSymbolKind kind)
    {
        foreach (var symbol in doc.Diagrams.SelectMany(d => d.NodeSymbols).Where(s => s.ModelObjectId == _id)) symbol.Kind = kind;
    }
}
