using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Reporting;
using Modeling.Application.Sessions;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.ObjectOriented;

namespace Modeling.Workbench.ViewModels;

/// <summary>编辑当前会话中指定的 BPM 节点或 UML 分类器；各页草稿一次提交，失败后保留可修正的内容。</summary>
public sealed partial class ModelObjectPropertiesViewModel : ObservableObject
{
    private readonly DocumentSession _session;
    private readonly Action _close;
    private BpmNode? _node;
    private OomClassifier? _classifier;
    private string _originalPreText = "", _originalPostText = "";

    private ModelObjectPropertiesViewModel(DocumentSession session, Action close)
    {
        _session = session;
        _close = close;
        ClassAttributes = new(false, NotifyEdited);
        ClassOperations = new(true, NotifyEdited);
    }

    /// <summary>打开流程节点（事件、处理、子流程、网关或资源）属性。</summary>
    public ModelObjectPropertiesViewModel(DocumentSession session, BpmNode node, Action close) : this(session, close)
    {
        _node = node;
        LaneChoices = BuildChoices(session.Document.BpmLanes.Select(l => new ModelPropertyChoice(l.Id, l.Name)), node.LaneId);
        var dataObjects = session.Document.Tables.Select(t => new ModelPropertyChoice(t.Id, $"表 · {t.DisplayName} ({t.Code})"))
            .Concat(session.Document.LogicalEntities.Select(e => new ModelPropertyChoice(e.Id, $"逻辑实体 · {e.DisplayName} ({e.Code})")));
        DataChoices = BuildChoices(dataObjects, node.RelatedDataObjectId);
        PrepareBpmChoices(node);
        LoadNode(node);
    }

    /// <summary>打开类、抽象类、接口或枚举，按稳定标识定位到指定的字段或操作。</summary>
    public ModelObjectPropertiesViewModel(DocumentSession session, OomClassifier classifier, string? memberId, Action close) : this(session, close)
    {
        _classifier = classifier;
        LoadClassifier(classifier, memberId, memberId);
        SelectedTab = HasClassMembers && classifier.Attributes.Any(a => a.Id == memberId) ? 1 :
            HasClassMembers && classifier.Operations.Any(o => o.Id == memberId) ? 2 : 0;
    }

    /// <summary>是否显示流程节点专属设置。</summary>
    public bool IsBpm => _node != null;
    /// <summary>当前属性表是否对应 UML 对象。</summary>
    public bool IsOom => _classifier != null;
    /// <summary>参与者和用例都可以编辑对象编号。</summary>
    public bool IsUseCaseObject => _classifier?.Kind is OomClassifierKind.Actor or OomClassifierKind.UseCase;
    /// <summary>仅用例含前置和后置条件。</summary>
    public bool IsUseCase => _classifier?.Kind == OomClassifierKind.UseCase;
    /// <summary>字段、操作和代码命名空间仅属于代码分类器。</summary>
    public bool HasClassMembers => IsOom && !IsUseCaseObject;
    /// <summary>普通类与抽象类允许修改其抽象性。</summary>
    public bool CanSetAbstract => _classifier?.Kind is OomClassifierKind.Class or OomClassifierKind.AbstractClass;
    /// <summary>显示实际节点或分类器种类。</summary>
    public string ObjectType => IsBpm ? _node!.Kind switch
    {
        BpmNodeKind.StartEvent => "开始事件", BpmNodeKind.EndEvent => "结束事件", BpmNodeKind.Process => "处理活动",
        BpmNodeKind.SubProcess => "子流程", BpmNodeKind.Decision => "决策", BpmNodeKind.Synchronization => "同步",
        BpmNodeKind.Resource => "资源", BpmNodeKind.Variable => "变量（数据对象）", BpmNodeKind.BoundaryEvent => "边界事件",
        BpmNodeKind.MessageFormat => "消息格式", BpmNodeKind.ChoreographyTask => "编排任务",
        BpmNodeKind.ConversationNode => "交谈节点", BpmNodeKind.ProcessShortcut => "流程快捷方式",
        BpmNodeKind.FileObject => "文件对象", BpmNodeKind.ExtendedObject => "扩展对象", _ => _node.Kind.ToString()
    } : _classifier!.Kind switch
    {
        OomClassifierKind.Interface => "接口", OomClassifierKind.Enum => "枚举", OomClassifierKind.AbstractClass => "抽象类",
        OomClassifierKind.Actor => "参与者", OomClassifierKind.UseCase => "用例", _ => "类"
    };
    /// <summary>标题包含实际对象名称和类别。</summary>
    public string Title => Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate(ObjectType), _node?.Name ?? _classifier?.DisplayName);
    /// <summary>类的有序字段或枚举值。</summary>
    public OomMemberListViewModel ClassAttributes { get; }
    /// <summary>类或接口的有序操作。</summary>
    public OomMemberListViewModel ClassOperations { get; }
    /// <summary>流程节点可选择的组织单元。</summary>
    public IReadOnlyList<ModelPropertyChoice> LaneChoices { get; } = [];
    /// <summary>可关联的数据表和逻辑实体。</summary>
    public IReadOnlyList<ModelPropertyChoice> DataChoices { get; } = [];
    /// <summary>当前编辑页，0 常规、1 属性、2 操作。</summary>
    [ObservableProperty] private int _selectedTab;
    /// <summary>面向业务用户显示的名称。</summary>
    [ObservableProperty] private string _name = "";
    /// <summary>BPM 代码或 UML 类代码。</summary>
    [ObservableProperty] private string _code = "";
    /// <summary>流程描述或类注释。</summary>
    [ObservableProperty] private string _comment = "";
    /// <summary>流程的执行人或岗位。</summary>
    [ObservableProperty] private string _performer = "";
    /// <summary>流程节点的组织泳道。</summary>
    [ObservableProperty] private ModelPropertyChoice? _selectedLane;
    /// <summary>流程引用的数据对象。</summary>
    [ObservableProperty] private ModelPropertyChoice? _selectedDataObject;
    /// <summary>分类器所属命名空间。</summary>
    [ObservableProperty] private string _namespaceName = "";
    /// <summary>参与者或用例的原始编号，按文本编辑以保留前导零。</summary>
    [ObservableProperty] private string _numberId = "";
    /// <summary>从原始条件转换的可读普通文本，只有实际改动才写回。</summary>
    [ObservableProperty] private string _preConditionText = "";
    [ObservableProperty] private string _postConditionText = "";
    /// <summary>有嵌入图形、二进制或无法完整解释的富文本时保护原条件。</summary>
    [ObservableProperty] private bool _preConditionReadOnly;
    [ObservableProperty] private bool _postConditionReadOnly;
    /// <summary>普通类的抽象性。</summary>
    [ObservableProperty] private bool _isAbstract;
    /// <summary>数据校验、访问权限或失效对象错误。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasError))] private string _errorText = "";
    /// <summary>是否存在可修正的错误。</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>维持导入但缺少目标的旧引用；用户可以选择空项明确解除引用。</summary>
    private static IReadOnlyList<ModelPropertyChoice> BuildChoices(IEnumerable<ModelPropertyChoice> candidates, string? current)
    {
        List<ModelPropertyChoice> options = [new(null, "（无）"), .. candidates];
        if (current != null && options.All(choice => choice.Id != current))
            options.Add(new(current, $"未找到对象 ({current})"));
        return options;
    }

    /// <summary>每次应用后从最新快照同步流程字段。</summary>
    private void LoadNode(BpmNode node)
    {
        Name = node.Name;
        Code = node.Code;
        Comment = node.Description;
        Performer = node.Performer;
        SelectedLane = LaneChoices.FirstOrDefault(l => l.Id == node.LaneId);
        SelectedDataObject = DataChoices.FirstOrDefault(d => d.Id == node.RelatedDataObjectId);
        LoadBpmMetadata(node);
    }

    /// <summary>每次应用后从真实分类器和其成员刷新草稿。</summary>
    private void LoadClassifier(OomClassifier classifier, string? attributeId, string? operationId)
    {
        Name = classifier.DisplayName;
        Code = classifier.Name;
        NamespaceName = classifier.Namespace;
        Comment = classifier.Comment;
        IsAbstract = classifier.Kind == OomClassifierKind.AbstractClass;
        NumberId = classifier.NumberId ?? "";
        if (IsUseCase)
        {
            PreConditionReadOnly = !RtfConditionText.TryRead(classifier.PreCondition, out _originalPreText);
            PostConditionReadOnly = !RtfConditionText.TryRead(classifier.PostCondition, out _originalPostText);
            PreConditionText = _originalPreText;
            PostConditionText = _originalPostText;
        }
        if (HasClassMembers)
        {
            ClassAttributes.Load(classifier, attributeId);
            ClassOperations.Load(classifier, operationId);
        }
    }

    partial void OnNameChanged(string value) => NotifyEdited();
    partial void OnCodeChanged(string value) => NotifyEdited();
    partial void OnCommentChanged(string value) => NotifyEdited();
    partial void OnPerformerChanged(string value) => NotifyEdited();
    partial void OnSelectedLaneChanged(ModelPropertyChoice? value) => NotifyEdited();
    partial void OnSelectedDataObjectChanged(ModelPropertyChoice? value) => NotifyEdited();
    partial void OnNamespaceNameChanged(string value) => NotifyEdited();
    partial void OnIsAbstractChanged(bool value) => NotifyEdited();
    partial void OnNumberIdChanged(string value) => NotifyEdited();
    partial void OnPreConditionTextChanged(string value) => NotifyEdited();
    partial void OnPostConditionTextChanged(string value) => NotifyEdited();
    private void NotifyEdited() => ApplyCommand.NotifyCanExecuteChanged();
    private bool PreChanged => IsUseCase && (PreConditionText ?? "").ReplaceLineEndings("\n") != _originalPreText;
    private bool PostChanged => IsUseCase && (PostConditionText ?? "").ReplaceLineEndings("\n") != _originalPostText;

    /// <summary>比较页面与源对象，让无修改的确认或浏览不产生撤销记录。</summary>
    private bool HasChanges()
    {
        if (_node is { } n)
            return (Name, Code, Performer, Comment, SelectedLane?.Id, SelectedDataObject?.Id) !=
                   (n.Name, n.Code, n.Performer, n.Description, n.LaneId, n.RelatedDataObjectId) || BpmMetadataChanged(n);
        if (_classifier is not { } cls) return false;
        if (IsUseCaseObject)
            return (Name, Code, Comment, NumberId) != (cls.DisplayName, cls.Name, cls.Comment, cls.NumberId ?? "") || PreChanged || PostChanged;
        return (Name, Code, NamespaceName, Comment, IsAbstract) !=
               (cls.DisplayName, cls.Name, cls.Namespace, cls.Comment, cls.Kind == OomClassifierKind.AbstractClass)
            || ClassAttributes.Items.Any(r => r.HasChanges) || ClassOperations.Items.Any(r => r.HasChanges)
            || !ClassAttributes.Items.Select(r => r.Id).SequenceEqual(cls.Attributes.Select(a => a.Id))
            || !ClassOperations.Items.Select(r => r.Id).SequenceEqual(cls.Operations.Select(o => o.Id));
    }

    /// <summary>提交后保持属性窗口打开。</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))] private void Apply() => TryApply();
    /// <summary>提交成功后关闭。</summary>
    [RelayCommand] private void Accept() { if (TryApply()) _close(); }
    /// <summary>丢弃未应用的全部草稿。</summary>
    [RelayCommand] private void Cancel() => _close();

    private bool TryApply()
    {
        if (!HasChanges()) return true;
        ErrorText = "";
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Code)) ErrorText = "名称和代码不能为空。";
        else if (_node is { } n && Code.Trim() != n.Code && _session.Document.BpmNodes.Any(other => other.Id != n.Id &&
            other.OwnerId == n.OwnerId && other.Kind == n.Kind && string.Equals(other.Code, Code.Trim(), StringComparison.OrdinalIgnoreCase)))
            ErrorText = $"同一范围内流程对象代码“{Code.Trim()}”重复。";
        else if (_node is { } bpm && ValidateBpmMetadata(bpm) is { } invalid) ErrorText = invalid;
        else if (_classifier is { } cls && (cls.Name != Code.Trim() || HasClassMembers && cls.Namespace != NamespaceName.Trim()) &&
            _session.Document.OomClassifiers.Any(other => other.Id != cls.Id && other.Name == Code.Trim() &&
                (IsUseCaseObject ? other.PackageId == cls.PackageId && other.Kind == cls.Kind :
                other.Namespace == NamespaceName.Trim() && other.Kind is not (OomClassifierKind.Actor or OomClassifierKind.UseCase))))
            ErrorText = $"同一范围内已存在该{ObjectType}代码“{Code.Trim()}”。";
        else if (PreChanged && PreConditionReadOnly || PostChanged && PostConditionReadOnly)
            ErrorText = "此条件包含纯文本编辑器无法改写的富文本内容，原文已保留。";
        if (HasError) { SelectedTab = 0; return false; }
        if (HasClassMembers && ClassAttributes.Validate() is { } fieldError) { ErrorText = fieldError; SelectedTab = 1; return false; }
        if (HasClassMembers && ClassOperations.Validate() is { } operationError) { ErrorText = operationError; SelectedTab = 2; return false; }
        try
        {
            if (_node != null) SaveNode(_node);
            else SaveClassifier(_classifier!);
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(ObjectType));
            NotifyEdited();
            return true;
        }
        catch (InvalidOperationException ex)
        {
            ErrorText = ex.Message;
            return false;
        }
    }

    /// <summary>一次提交流程节点及稳定的泳道和数据对象引用，保留流程连线及图形标识。</summary>
    private void SaveNode(BpmNode source)
    {
        if (!ReferenceEquals(_session.Document.FindBpmNode(source.Id), source))
            throw new InvalidOperationException("流程节点已在其他操作中改变，请取消并重新打开。");
        _session.ExecuteEdit($"编辑流程节点 {Code.Trim()}", doc =>
        {
            var node = doc.FindBpmNode(source.Id)!;
            node.Name = Name.Trim();
            node.Code = Code.Trim();
            node.Performer = Performer?.Trim() ?? "";
            node.Description = Comment ?? "";
            node.LaneId = SelectedLane?.Id;
            node.RelatedDataObjectId = SelectedDataObject?.Id;
            SaveBpmMetadata(doc, node);
        });
        _node = _session.Document.FindBpmNode(source.Id)!;
        PrepareBpmChoices(_node);
        OnPropertyChanged(nameof(HostChoices));
        OnPropertyChanged(nameof(InitiatorChoices));
        OnPropertyChanged(nameof(ResponderChoices));
        OnPropertyChanged(nameof(HasMultipleBoundaryHosts));
        OnPropertyChanged(nameof(SingleBoundaryHost));
        LoadNode(_node);
    }

    /// <summary>一次提交常规、字段和操作，保留来源标识和图中指向此分类器的关系。</summary>
    private void SaveClassifier(OomClassifier source)
    {
        if (!ReferenceEquals(_session.Document.FindOomClassifier(source.Id), source))
            throw new InvalidOperationException("分类器已在其他操作中改变，请取消并重新打开。");
        string? fieldId = ClassAttributes.Selected?.Id, operationId = ClassOperations.Selected?.Id;
        _session.ExecuteEdit($"编辑 UML 分类器 {Code.Trim()}", doc =>
        {
            var cls = doc.FindOomClassifier(source.Id)!;
            cls.DisplayName = Name.Trim();
            cls.Name = Code.Trim();
            cls.Comment = Comment ?? "";
            if (IsUseCaseObject)
            {
                if (NumberId != (source.NumberId ?? "")) cls.NumberId = string.IsNullOrWhiteSpace(NumberId) ? null : NumberId.Trim();
                if (PreChanged) cls.PreCondition = RtfConditionText.Write(PreConditionText);
                if (PostChanged) cls.PostCondition = RtfConditionText.Write(PostConditionText);
            }
            else
            {
                cls.Namespace = NamespaceName?.Trim() ?? "";
                if (CanSetAbstract) cls.Kind = IsAbstract ? OomClassifierKind.AbstractClass : OomClassifierKind.Class;
                cls.Attributes = ClassAttributes.Items.Select(m => m.ToAttribute()).ToList();
                cls.Operations = ClassOperations.Items.Select(m => m.ToOperation()).ToList();
            }
        });
        _classifier = _session.Document.FindOomClassifier(source.Id)!;
        LoadClassifier(_classifier, fieldId, operationId);
    }
}
