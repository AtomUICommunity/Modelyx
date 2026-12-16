using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Documents;

namespace Modeling.Workbench.ViewModels;

public sealed partial class ModelObjectPropertiesViewModel
{
    public bool IsBoundaryEvent => _node?.Kind == BpmNodeKind.BoundaryEvent;
    public bool IsChoreography => _node?.Kind == BpmNodeKind.ChoreographyTask;
    public bool IsProcessShortcut => _node?.Kind == BpmNodeKind.ProcessShortcut;
    /// <summary>文件对象可在专页直接维护可解码的内嵌文本。</summary>
    public bool IsFileObject => _node?.Kind == BpmNodeKind.FileObject;
    /// <summary>扩展对象独立展示源文件扩展属性定义。</summary>
    public bool IsExtendedObject => _node?.Kind == BpmNodeKind.ExtendedObject;
    /// <summary>普通流程活动可指定组织泳道、执行角色和关联数据。</summary>
    public bool HasFlowAssignment => IsBpm && !IsFileObject && !IsExtendedObject;
    /// <summary>二进制或其他编码的原始文件内容由持久化层保留。</summary>
    public bool FileIsReadOnly => _fileText == null;
    /// <summary>源文件扩展字段可能包含类型和长度信息；以只读原文显示。</summary>
    public string ExtensionText => _node?.ExtendedAttributesText ?? "";
    private BpmEmbeddedText? _fileText;
    [ObservableProperty] private string _fileContents = "";
    partial void OnFileContentsChanged(string value) => NotifyEdited();
    private bool FileTextChanged => IsFileObject && _fileText != null && (FileContents ?? "").ReplaceLineEndings("\n") != _fileText.Text;
    public bool SingleBoundaryHost => IsBoundaryEvent && !HasMultipleBoundaryHosts;
    public IReadOnlyList<ModelPropertyChoice> HostChoices { get; private set; } = [];
    public IReadOnlyList<ModelPropertyChoice> InitiatorChoices { get; private set; } = [];
    public IReadOnlyList<ModelPropertyChoice> ResponderChoices { get; private set; } = [];
    public bool HasMultipleBoundaryHosts { get; private set; }
    private string? _originalBoundaryHost;

    [ObservableProperty] private string _stereotype = "";
    [ObservableProperty] private string _shortcutTargetId = "";
    [ObservableProperty] private ModelPropertyChoice? _selectedBoundaryHost;
    [ObservableProperty] private ModelPropertyChoice? _selectedInitiator;
    [ObservableProperty] private ModelPropertyChoice? _selectedResponder;

    partial void OnStereotypeChanged(string value) => NotifyEdited();
    partial void OnShortcutTargetIdChanged(string value) => NotifyEdited();
    partial void OnSelectedBoundaryHostChanged(ModelPropertyChoice? value) => NotifyEdited();
    partial void OnSelectedInitiatorChanged(ModelPropertyChoice? value) => NotifyEdited();
    partial void OnSelectedResponderChanged(ModelPropertyChoice? value) => NotifyEdited();

    private static bool CanHost(BpmNode n) => n.Kind is BpmNodeKind.Process or BpmNodeKind.SubProcess or BpmNodeKind.ChoreographyTask;

    /// <summary>按流的 EventParent 和嵌套图符区分单宿主和被多个活动共用的同一事件。</summary>
    private void PrepareBpmChoices(BpmNode node)
    {
        var doc = _session.Document;
        if (IsChoreography)
        {
            var people = doc.BpmLanes.Select(l => new ModelPropertyChoice(l.Id, l.Name));
            InitiatorChoices = BuildChoices(people, node.InitiatingParticipantId);
            ResponderChoices = BuildChoices(people, node.RespondingParticipantId);
        }
        if (!IsBoundaryEvent) return;
        var hosts = doc.BpmFlows.Where(f => f.SourceNodeId == node.Id && f.EventParentId != null)
            .Select(f => f.EventParentId!).ToHashSet(StringComparer.Ordinal);
        foreach (var d in doc.Diagrams)
            foreach (var symbol in d.NodeSymbols.Where(s => s.ModelObjectId == node.Id && s.ParentSymbolId != null))
                if (d.NodeSymbols.FirstOrDefault(s => s.Id == symbol.ParentSymbolId)?.ModelObjectId is { } host &&
                    doc.FindBpmNode(host) is { } parent && CanHost(parent)) hosts.Add(host);
        HasMultipleBoundaryHosts = hosts.Count > 1;
        _originalBoundaryHost = hosts.FirstOrDefault() ?? (node.OwnerId != null && doc.FindBpmNode(node.OwnerId) is { } owner && CanHost(owner) ? owner.Id : null);
        HostChoices = BuildChoices(doc.BpmNodes.Where(n => n.Id != node.Id && CanHost(n)).Select(n => new ModelPropertyChoice(n.Id, n.Name)), _originalBoundaryHost);
    }

    private void LoadBpmMetadata(BpmNode node)
    {
        if (IsFileObject)
        {
            _fileText = BpmEmbeddedText.Read(node.EmbeddedFileContent);
            FileContents = _fileText?.Text ?? "此文件以二进制或其他字符编码存储。";
        }
        Stereotype = node.Stereotype ?? "";
        ShortcutTargetId = node.ShortcutTargetId ?? "";
        SelectedInitiator = InitiatorChoices.FirstOrDefault(o => o.Id == node.InitiatingParticipantId);
        SelectedResponder = ResponderChoices.FirstOrDefault(o => o.Id == node.RespondingParticipantId);
        SelectedBoundaryHost = HostChoices.FirstOrDefault(o => o.Id == _originalBoundaryHost);
    }

    private bool BpmMetadataChanged(BpmNode n) => FileTextChanged || Stereotype != (n.Stereotype ?? "") ||
        IsProcessShortcut && ShortcutTargetId != (n.ShortcutTargetId ?? "") ||
        IsChoreography && (SelectedInitiator?.Id != n.InitiatingParticipantId || SelectedResponder?.Id != n.RespondingParticipantId) ||
        SingleBoundaryHost && SelectedBoundaryHost?.Id != _originalBoundaryHost;

    private string? ValidateBpmMetadata(BpmNode n)
    {
        var doc = _session.Document;
        if (IsProcessShortcut && ShortcutTargetId != (n.ShortcutTargetId ?? ""))
        {
            string target = (ShortcutTargetId ?? "").Trim();
            if (target.Length == 0) return "流程快捷方式需要指定目标 ObjectID。";
            bool guidTarget = Guid.TryParse(target, out var guid);
            var localTarget = doc.BpmNodes.FirstOrDefault(node => node.Id == target || guidTarget && Guid.TryParse(node.Id, out var local) && local == guid);
            if (localTarget?.Id == n.Id) return "快捷方式不能指向自身。";
            if (localTarget != null && localTarget.Kind is not (BpmNodeKind.Process or BpmNodeKind.SubProcess))
                return "本模型中的快捷方式目标必须是流程活动或子流程。";
            if (!guidTarget && localTarget == null)
                return "请选择本模型中的目标流程标识，或输入外部目标的 GUID。";
        }
        if (IsChoreography && (SelectedInitiator?.Id != n.InitiatingParticipantId || SelectedResponder?.Id != n.RespondingParticipantId) &&
            SelectedInitiator?.Id is { } initiating && initiating == SelectedResponder?.Id) return "编排任务的发起方和响应方必须不同。";
        if (IsChoreography && (MissingParticipant(SelectedInitiator, n.InitiatingParticipantId) || MissingParticipant(SelectedResponder, n.RespondingParticipantId)))
            return "所选编排参与方已不存在，请重新选择。";
        if (SingleBoundaryHost && SelectedBoundaryHost?.Id is { } host && host != _originalBoundaryHost &&
            (doc.FindBpmNode(host) is not { } parent || !CanHost(parent))) return "边界事件需要选择已存在的宿主活动。";
        return null;

        bool MissingParticipant(ModelPropertyChoice? choice, string? original) => choice?.Id is { } id && id != original && doc.BpmLanes.All(l => l.Id != id);
    }

    private void SaveBpmMetadata(ModelDocument doc, BpmNode node)
    {
        if (FileTextChanged) node.EmbeddedFileContent = _fileText!.Encode(FileContents);
        if (Stereotype != (node.Stereotype ?? "")) node.Stereotype = string.IsNullOrWhiteSpace(Stereotype) ? null : Stereotype.Trim();
        if (IsProcessShortcut && ShortcutTargetId != (node.ShortcutTargetId ?? "")) node.ShortcutTargetId = ShortcutTargetId.Trim();
        if (IsChoreography)
        {
            node.InitiatingParticipantId = SelectedInitiator?.Id;
            node.RespondingParticipantId = SelectedResponder?.Id;
        }
        if (!SingleBoundaryHost || SelectedBoundaryHost?.Id == _originalBoundaryHost) return;
        string? newHost = SelectedBoundaryHost?.Id;
        // 源文件定义可直属模型或包，宿主由活动上的事件图符及流单独标明。保留已有包归属。
        if (node.OwnerId == null || node.OwnerId == _originalBoundaryHost) node.OwnerId = newHost;
        foreach (var f in doc.BpmFlows.Where(f => f.SourceNodeId == node.Id && (f.EventParentId == _originalBoundaryHost || f.EventParentId == null)))
            f.EventParentId = newHost;
        foreach (var diagram in doc.Diagrams)
        {
            foreach (var shape in diagram.NodeSymbols.Where(s => s.ModelObjectId == node.Id)) BpmBoundaryAttachment.Move(diagram, shape, newHost);
        }
    }
}
