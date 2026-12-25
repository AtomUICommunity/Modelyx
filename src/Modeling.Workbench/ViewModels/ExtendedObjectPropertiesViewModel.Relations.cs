using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Sessions;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.DataMovement;
using Modeling.Domain.Documents;
using Modeling.Domain.EnterpriseArchitecture;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;
using Modeling.Domain.ProjectModel;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

public sealed partial class ExtendedObjectPropertiesViewModel
{
    /// <summary>从不同图纸和对象树进入同一条业务关系。</summary>
    public static bool HasModelRelation(ModelDocument document, string id) => ModelRelationEditor.Find(document, id) != null;
    public bool IsRelation => _category == "ModelRelation";
    /// <summary>只读的端点顺序，用户可以区分基数、角色或外键连接归属。</summary>
    [ObservableProperty] private string _relationEndpoints = "";

    /// <summary>关系可视化预览图中左端实体名称。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasVisualRelationDiagram))] private string _relationSourceName = "";

    /// <summary>关系可视化预览图中右端实体名称。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasVisualRelationDiagram))] private string _relationTargetName = "";

    /// <summary>关系可视化预览图中左端基数或角色徽章。</summary>
    [ObservableProperty] private string _relationSourceBadge = "";

    /// <summary>关系可视化预览图中右端基数或角色徽章。</summary>
    [ObservableProperty] private string _relationTargetBadge = "";

    /// <summary>是否展示顶部可视化「实体 A ── 实体 B」关系示意图。</summary>
    public bool HasVisualRelationDiagram => IsRelation && RelationSourceName.Length > 0 && RelationTargetName.Length > 0;

    /// <summary>当前关系是否支持 1:N / 1:1 / M:N 一键基数预设按钮。</summary>
    public bool SupportsCardinalityPresets => _source is ConceptualRelationship or LogicalRelationship;

    /// <summary>一键套用常用关系基数预设（1:N / 1:1 / M:N / 依赖标识）。</summary>
    /// <param name="preset">预设标识（1:N / 1:1 / M:N / Dependent）。</param>
    [RelayCommand]
    private void ApplyRelationPreset(string? preset)
    {
        if (string.IsNullOrWhiteSpace(preset))
        {
            return;
        }

        if (_source is ConceptualRelationship)
        {
            switch (preset)
            {
                case "1:N":
                    SetChoiceValue("OneToTwoCardinality", CardinalityKind.ZeroOrMany.ToString());
                    SetChoiceValue("TwoToOneCardinality", CardinalityKind.ExactlyOne.ToString());
                    break;
                case "1:1":
                    SetChoiceValue("OneToTwoCardinality", CardinalityKind.ExactlyOne.ToString());
                    SetChoiceValue("TwoToOneCardinality", CardinalityKind.ExactlyOne.ToString());
                    break;
                case "M:N":
                    SetChoiceValue("OneToTwoCardinality", CardinalityKind.ZeroOrMany.ToString());
                    SetChoiceValue("TwoToOneCardinality", CardinalityKind.ZeroOrMany.ToString());
                    break;
                case "Dependent":
                    SetChoiceValue("IsDependent", "True");
                    break;
            }
        }
        else if (_source is LogicalRelationship)
        {
            switch (preset)
            {
                case "1:N":
                    SetChoiceValue("ParentCardinality", CardinalityKind.ExactlyOne.ToString());
                    SetChoiceValue("ChildCardinality", CardinalityKind.ZeroOrMany.ToString());
                    break;
                case "1:1":
                    SetChoiceValue("ParentCardinality", CardinalityKind.ExactlyOne.ToString());
                    SetChoiceValue("ChildCardinality", CardinalityKind.ZeroOrOne.ToString());
                    break;
                case "M:N":
                    SetChoiceValue("ParentCardinality", CardinalityKind.ZeroOrMany.ToString());
                    SetChoiceValue("ChildCardinality", CardinalityKind.ZeroOrMany.ToString());
                    break;
                case "Dependent":
                    SetChoiceValue("IsIdentifying", "True");
                    break;
            }
        }

        RefreshRelationPreviewBadges();
    }

    /// <summary>按底层字段值同步刷新顶部关系预览图的基数徽章。</summary>
    private void RefreshRelationPreviewBadges()
    {
        if (_source is ConceptualRelationship)
        {
            RelationSourceBadge = FormatChoiceBadge("TwoToOneCardinality");
            RelationTargetBadge = FormatChoiceBadge("OneToTwoCardinality");
        }
        else if (_source is LogicalRelationship)
        {
            RelationSourceBadge = FormatChoiceBadge("ParentCardinality");
            RelationTargetBadge = FormatChoiceBadge("ChildCardinality");
        }
        else if (_source is OomRelationship)
        {
            RelationSourceBadge = Fields.FirstOrDefault(f => f.Key == "SourceMultiplicity")?.Value ?? "";
            RelationTargetBadge = Fields.FirstOrDefault(f => f.Key == "TargetMultiplicity")?.Value ?? "";
        }
    }

    /// <summary>将指定下拉字段选中为目标枚举值。</summary>
    private void SetChoiceValue(string key, string value)
    {
        ExtendedObjectFieldViewModel? field = Fields.FirstOrDefault(f => f.Key == key);
        ModelPropertyChoice? match = field?.Choices?.FirstOrDefault(c => string.Equals(c.Id, value, StringComparison.OrdinalIgnoreCase));
        if (field is not null && match is not null)
        {
            field.SelectedChoice = match;
        }
    }

    /// <summary>格式化基数字段的展示徽章文本。</summary>
    private string FormatChoiceBadge(string key) =>
        Fields.FirstOrDefault(f => f.Key == key)?.SelectedChoice?.Label ?? "";

    private static readonly ModelPropertyChoice[] BooleanOptions = [new("False", "否"), new("True", "是")];
    public bool IsInheritance => _source is ConceptualInheritance or LogicalInheritance;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyCommand))] private bool _generateParent;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyCommand))] private bool? _generateChildren;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyCommand)), NotifyPropertyChangedFor(nameof(PrimaryOnly))]
    private bool _inheritAll;
    public bool PrimaryOnly { get => !InheritAll; set { if (value) InheritAll = false; } }
    private (bool Parent, bool? Children, bool All) _initialGeneration;
    private bool GenerationChanged => IsInheritance && _initialGeneration != (GenerateParent, GenerateChildren, InheritAll);

    private void LoadGeneration(bool parent, IEnumerable<bool> children, bool all, InheritanceGenerationMode mode)
    {
        var states = children.Distinct().ToArray();
        GenerateParent = parent && mode != InheritanceGenerationMode.GenerateChildrenOnly;
        GenerateChildren = mode == InheritanceGenerationMode.GenerateParentOnly ? false : states.Length > 1 ? null : states.FirstOrDefault(true);
        InheritAll = all;
        _initialGeneration = (GenerateParent, GenerateChildren, InheritAll);
        OnPropertyChanged(nameof(IsInheritance));
    }

    private static readonly ModelPropertyChoice[] CardinalityOptions = Enum.GetValues<CardinalityKind>()
        .Select(k => new ModelPropertyChoice(k.ToString(), ModelRelationEditor.Cardinality(k))).ToArray();

    /// <summary>初始化该关系真实具备的字段，不为不具备语义的模型虚构可编辑选项。</summary>
    private void LoadRelation(ModelDocument doc, object relation)
    {
        string Cdm(string id) => doc.FindConceptualEntity(id)?.DisplayName ?? id;
        string Ldm(string id) => doc.FindLogicalEntity(id)?.DisplayName ?? id;
        switch (relation)
        {
            case ConceptualRelationship c:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("概念关系"), c.DisplayName);
                RelationSourceName = Cdm(c.EntityOneId);
                RelationTargetName = Cdm(c.EntityTwoId);
                RelationEndpoints = $"实体一　{RelationSourceName}　→　实体二　{RelationTargetName}";
                Add("DisplayName", "名称", c.DisplayName); Add("Code", "代码", c.Code);
                Add("OneToTwoRole", "实体一 → 二 角色", c.OneToTwoRole);
                Add("OneToTwoCardinality", "实体一 → 二 基数", c.OneToTwoCardinality.ToString(), choices: CardinalityOptions);
                Add("TwoToOneRole", "实体二 → 一 角色", c.TwoToOneRole);
                Add("TwoToOneCardinality", "实体二 → 一 基数", c.TwoToOneCardinality.ToString(), choices: CardinalityOptions);
                Add("IsDependent", "依赖关系", c.IsDependent.ToString(), choices: BooleanOptions);
                Add("DependentRole", "依赖的一端", c.DependentRole, choices:
                    [new("A", "实体一 · " + RelationSourceName), new("B", "实体二 · " + RelationTargetName)]);
                Add("Comment", "注释", c.Comment, true);
                break;
            case LogicalRelationship l:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("逻辑关系"), l.DisplayName);
                RelationSourceName = Ldm(l.ParentEntityId);
                RelationTargetName = Ldm(l.ChildEntityId);
                RelationEndpoints = $"父实体　{RelationSourceName}　　子实体　{RelationTargetName}";
                Add("DisplayName", "名称", l.DisplayName); Add("Code", "代码", l.Code);
                Add("ParentCardinality", "父端基数", l.ParentCardinality.ToString(), choices: CardinalityOptions);
                Add("ChildCardinality", "子端基数", l.ChildCardinality.ToString(), choices: CardinalityOptions);
                Add("IsIdentifying", "标识关系", l.IsIdentifying.ToString(), choices: BooleanOptions);
                Add("ParentToChildRole", "父 → 子 角色", l.ParentToChildRole);
                Add("ChildToParentRole", "子 → 父 角色", l.ChildToParentRole);
                Add("Comment", "注释", l.Comment, true);
                break;
            case ConceptualInheritance i:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("概念继承"), i.Name);
                RelationSourceName = string.Join("、", i.ChildEntityIds.Select(Cdm));
                RelationTargetName = Cdm(i.ParentEntityId);
                RelationSourceBadge = "子实体";
                RelationTargetBadge = "父实体";
                RelationEndpoints = $"父实体（超类型）　{RelationTargetName}　◀── 继承自 ──　子实体　{RelationSourceName}";
                Add("Name", "继承名称", i.Name);
                Add("ParentEntityId", "父实体（超类型）", i.ParentEntityId, choices: doc.ConceptualEntities.Select(e => new ModelPropertyChoice(e.Id, $"{e.DisplayName} ({e.Code})")));
                LoadGeneration(doc.ConceptualEntities.FirstOrDefault(e => e.Id == i.ParentEntityId)?.Generated ?? true,
                    doc.ConceptualEntities.Where(e => i.ChildEntityIds.Contains(e.Id)).Select(e => e.Generated), i.InheritAll, i.GenerationMode);
                Add("IsMutuallyExclusive", "子类型互斥", i.IsMutuallyExclusive.ToString(), choices: BooleanOptions);
                Add("IsComplete", "完整继承", i.IsComplete.ToString(), choices: BooleanOptions);
                break;
            case LogicalInheritance i:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("逻辑继承"), i.Name);
                RelationSourceName = string.Join("、", i.ChildEntityIds.Select(Ldm));
                RelationTargetName = Ldm(i.ParentEntityId);
                RelationSourceBadge = "子实体";
                RelationTargetBadge = "父实体";
                RelationEndpoints = $"父实体（超类型）　{RelationTargetName}　◀── 继承自 ──　子实体　{RelationSourceName}";
                Add("Name", "继承名称", i.Name);
                Add("ParentEntityId", "父实体（超类型）", i.ParentEntityId, choices: doc.LogicalEntities.Select(e => new ModelPropertyChoice(e.Id, $"{e.DisplayName} ({e.Code})")));
                LoadGeneration(doc.LogicalEntities.FirstOrDefault(e => e.Id == i.ParentEntityId)?.Generated ?? true,
                    doc.LogicalEntities.Where(e => i.ChildEntityIds.Contains(e.Id)).Select(e => e.Generated), i.InheritAll, i.GenerationMode);
                break;
            case BpmFlow f:
                LoadBpmFlow(doc, f); break;
            case OomRelationship r:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("UML 关系"), r.Name);
                RelationSourceName = doc.FindOomClassifier(r.SourceClassifierId)?.DisplayName ?? r.SourceClassifierId;
                RelationTargetName = doc.FindOomClassifier(r.TargetClassifierId)?.DisplayName ?? r.TargetClassifierId;
                RelationEndpoints = $"{RelationSourceName}　→　{RelationTargetName}　（{r.Kind}）";
                Add("Name", "名称", r.Name); Add("Code", "代码", r.Code);
                Add("SourceMultiplicity", "源端多重性", r.SourceMultiplicity); Add("TargetMultiplicity", "目标端多重性", r.TargetMultiplicity);
                break;
            case ForeignKey fk:
                RelationSourceName = doc.FindTable(fk.ChildTableId)?.DisplayName ?? fk.ChildTableId;
                RelationTargetName = doc.FindTable(fk.ParentTableId)?.DisplayName ?? fk.ParentTableId;
                LoadReference(doc, fk);
                break;
            case DmmFlow f:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("数据移动流"), f.Label);
                RelationSourceName = doc.DmmNodes.FirstOrDefault(n => n.Id == f.SourceNodeId)?.Name ?? f.SourceNodeId;
                RelationTargetName = doc.DmmNodes.FirstOrDefault(n => n.Id == f.TargetNodeId)?.Name ?? f.TargetNodeId;
                RelationEndpoints = $"{RelationSourceName}　→　{RelationTargetName}";
                Add("Label", "名称", f.Label);
                break;
            case EamLink e:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("架构关系"), e.Name);
                RelationSourceName = doc.EamNodes.FirstOrDefault(n => n.Id == e.SourceNodeId)?.Name ?? e.SourceNodeId;
                RelationTargetName = doc.EamNodes.FirstOrDefault(n => n.Id == e.TargetNodeId)?.Name ?? e.TargetNodeId;
                RelationEndpoints = $"{RelationSourceName}　→　{RelationTargetName}";
                Add("Name", "名称", e.Name); Add("LinkType", "关系类型", e.LinkType);
                break;
            case ProjectDependencyLink p:
                Title = Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("项目依赖"), p.DependencyType);
                RelationSourceName = doc.ProjectDocuments.FirstOrDefault(n => n.Id == p.SourceDocumentId)?.Name ?? p.SourceDocumentId;
                RelationTargetName = doc.ProjectDocuments.FirstOrDefault(n => n.Id == p.TargetDocumentId)?.Name ?? p.TargetDocumentId;
                RelationEndpoints = $"{RelationSourceName}　→　{RelationTargetName}";
                Add("DependencyType", "依赖类型", p.DependencyType);
                break;
        }

        RefreshRelationPreviewBadges();
        OnPropertyChanged(nameof(SupportsCardinalityPresets));
    }

    private string Edited(string field, string original, bool trim = true) =>
        FindField(field).IsChanged ? trim ? Text(field) : Raw(field) : original;
    private T Selected<T>(string key) where T : struct, Enum => Enum.Parse<T>(Text(key));

    private string? ValidateRelation(ModelDocument doc)
    {
        foreach (var field in Fields.Where(f => f.IsChanged))
        {
            if ((field.Key is "DisplayName" or "ConstraintName" or "DependencyType" or "LinkType" ||
                field.Key == "Code" && _source is ConceptualRelationship or LogicalRelationship) && string.IsNullOrWhiteSpace(field.Value))
                return $"“{field.Label}”不能为空。";
            if (field.Key is "SourceMultiplicity" or "TargetMultiplicity" && !IsMultiplicity(field.Value.Trim()))
                return $"“{field.Label}”请填写整数、* 或下限..上限，例如 0..*。";
        }
        if (_source is ForeignKey fk) return ValidateReference(doc, fk);
        return null;
    }

    /// <summary>验证新输入的 UML 多重性，旧工程中未改动的自定义表达式原样保留。</summary>
    private static bool IsMultiplicity(string value)
    {
        if (value.Length == 0) return true;
        foreach (string part in value.Split(',', StringSplitOptions.TrimEntries))
        {
            if (part is "*" or "n") continue;
            var bounds = part.Split("..", StringSplitOptions.TrimEntries);
            if (bounds.Length > 2 || !uint.TryParse(bounds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first)) return false;
            if (bounds.Length == 2 && bounds[1] is not ("*" or "n") &&
                (!uint.TryParse(bounds[1], NumberStyles.None, CultureInfo.InvariantCulture, out var last) || last < first)) return false;
        }
        return true;
    }

    private void UpdateRelation(ModelDocument doc, object relation)
    {
        switch (relation)
        {
            case ConceptualRelationship c:
                c.DisplayName = Edited("DisplayName", c.DisplayName); c.Code = Edited("Code", c.Code);
                c.OneToTwoRole = Edited("OneToTwoRole", c.OneToTwoRole); c.TwoToOneRole = Edited("TwoToOneRole", c.TwoToOneRole);
                c.OneToTwoCardinality = Selected<CardinalityKind>("OneToTwoCardinality"); c.TwoToOneCardinality = Selected<CardinalityKind>("TwoToOneCardinality");
                c.IsDependent = bool.Parse(Text("IsDependent")); c.Comment = Edited("Comment", c.Comment, false);
                c.DependentRole = Edited("DependentRole", c.DependentRole);
                break;
            case LogicalRelationship l:
                l.DisplayName = Edited("DisplayName", l.DisplayName); l.Code = Edited("Code", l.Code);
                l.ParentCardinality = Selected<CardinalityKind>("ParentCardinality"); l.ChildCardinality = Selected<CardinalityKind>("ChildCardinality");
                l.IsIdentifying = bool.Parse(Text("IsIdentifying")); l.Comment = Edited("Comment", l.Comment, false);
                l.ParentToChildRole = Edited("ParentToChildRole", l.ParentToChildRole);
                l.ChildToParentRole = Edited("ChildToParentRole", l.ChildToParentRole);
                break;
            case ConceptualInheritance i:
                i.Name = Edited("Name", i.Name);
                i.ParentEntityId = Edited("ParentEntityId", i.ParentEntityId);
                if (GenerationChanged)
                {
                    i.GenerationMode = InheritanceGenerationMode.GenerateParentAndChildren;
                    i.InheritAll = InheritAll;
                    if (doc.ConceptualEntities.FirstOrDefault(e => e.Id == i.ParentEntityId) is { } parentConceptual)
                        parentConceptual.Generated = GenerateParent;
                    if (GenerateChildren is bool childrenConceptual)
                        foreach (var child in doc.ConceptualEntities.Where(e => i.ChildEntityIds.Contains(e.Id)))
                            child.Generated = childrenConceptual;
                }
                i.IsMutuallyExclusive = bool.Parse(Text("IsMutuallyExclusive"));
                i.IsComplete = bool.Parse(Text("IsComplete"));
                break;
            case LogicalInheritance i:
                i.Name = Edited("Name", i.Name);
                i.ParentEntityId = Edited("ParentEntityId", i.ParentEntityId);
                if (GenerationChanged)
                {
                    i.GenerationMode = InheritanceGenerationMode.GenerateParentAndChildren;
                    i.InheritAll = InheritAll;
                    if (doc.LogicalEntities.FirstOrDefault(e => e.Id == i.ParentEntityId) is { } parentLogical)
                        parentLogical.Generated = GenerateParent;
                    if (GenerateChildren is bool childrenLogical)
                        foreach (var child in doc.LogicalEntities.Where(e => i.ChildEntityIds.Contains(e.Id)))
                            child.Generated = childrenLogical;
                }
                break;
            case BpmFlow f: UpdateBpmFlow(doc, f); break;
            case OomRelationship r:
                r.Name = Edited("Name", r.Name);
                if (FindField("Code").IsChanged) r.Code = Text("Code");
                r.SourceMultiplicity = Edited("SourceMultiplicity", r.SourceMultiplicity);
                r.TargetMultiplicity = Edited("TargetMultiplicity", r.TargetMultiplicity);
                break;
            case ForeignKey fk: UpdateReference(fk); break;
            case DmmFlow f: f.Label = Edited("Label", f.Label); break;
            case EamLink e: e.Name = Edited("Name", e.Name); e.LinkType = Edited("LinkType", e.LinkType); break;
            case ProjectDependencyLink p: p.DependencyType = Edited("DependencyType", p.DependencyType); break;
        }
    }
}
