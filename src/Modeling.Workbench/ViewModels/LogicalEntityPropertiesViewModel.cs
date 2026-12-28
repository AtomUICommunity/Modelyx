using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Sessions;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>逻辑实体属性窗口。属性及主/备用标识符的全部变更在同一撤销步骤中生效。</summary>
public sealed partial class LogicalEntityPropertiesViewModel : ObservableObject
{
    private readonly DocumentSession _session;
    private readonly Action _close;
    private readonly IReadOnlyList<ModelDocument> _externalModels;
    private readonly Func<bool>? _enforceUniqueCodes;
    private readonly HashSet<string> _externalReusedRows = [];
    private LogicalEntity _source;
    private bool _syncing;

    /// <summary>按真实属性或标识符的稳定标识打开对应页。</summary>
    /// <param name="session">当前文档会话。</param>
    /// <param name="entity">待编辑的逻辑实体快照。</param>
    /// <param name="memberId">可选的初始定位属性或标识符标识。</param>
    /// <param name="close">关闭属性窗口的回调。</param>
    /// <param name="externalModels">同一工作区中其他已打开的模型文档，供跨模型复用与全局代码唯一校验使用。</param>
    /// <param name="enforceUniqueCodes">工作区全局代码唯一开关读取器。</param>
    public LogicalEntityPropertiesViewModel(DocumentSession session, LogicalEntity entity, string? memberId, Action close,
        IReadOnlyList<ModelDocument>? externalModels = null, Func<bool>? enforceUniqueCodes = null)
    {
        _session = session;
        _source = entity;
        _close = close;
        _externalModels = externalModels ?? [];
        _enforceUniqueCodes = enforceUniqueCodes;
        Load(memberId, memberId);
        SelectedTab = entity.Attributes.Any(a => a.Id == memberId) ? 1 : entity.Identifiers.Any(i => i.Id == memberId) ? 2 : 0;
    }

    /// <summary>实体属性窗口标题。</summary>
    public string Title => Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("逻辑实体"), $"{_source.DisplayName} ({_source.Code})");
    /// <summary>有序逻辑属性。</summary>
    public ObservableCollection<LogicalAttributeDraftViewModel> Attributes { get; } = [];
    /// <summary>此实体独立定义的主标识与备用标识。</summary>
    public ObservableCollection<LogicalIdentifierDraftViewModel> Identifiers { get; } = [];
    /// <summary>类型下拉框的逻辑类型。</summary>
    public static IReadOnlyList<LogicalDataType> Types { get; } = Enum.GetValues<LogicalDataType>();
    /// <summary>实体名称。</summary>
    [ObservableProperty] private string _name = "";
    /// <summary>实体代码。</summary>
    [ObservableProperty] private string _code = "";
    /// <summary>实体注释。</summary>
    [ObservableProperty] private string _comment = "";
    /// <summary>常规、属性、标识符页签索引。</summary>
    [ObservableProperty] private int _selectedTab;
    /// <summary>属性页选择。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasAttribute))] private LogicalAttributeDraftViewModel? _selectedAttribute;
    /// <summary>标识符页选择。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasIdentifier))] private LogicalIdentifierDraftViewModel? _selectedIdentifier;
    /// <summary>有序成员中的当前项。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMember))] private LogicalIdentifierMemberViewModel? _selectedMember;
    /// <summary>可加入当前标识符的属性。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAddMember))] private LogicalAttributeDraftViewModel? _availableAttribute;
    /// <summary>是否选中了属性、标识符或成员，供对应界面启用相关动作。</summary>
    public bool HasAttribute => SelectedAttribute != null;
    /// <summary>当前标识符可以编辑。</summary>
    public bool HasIdentifier => SelectedIdentifier != null;
    /// <summary>可以移除或排序当前成员。</summary>
    public bool HasMember => SelectedMember != null;
    /// <summary>存在尚可加入的属性。</summary>
    public bool CanAddMember => AvailableAttribute != null;
    /// <summary>同一标识符不能重复引用同一属性。</summary>
    public IReadOnlyList<LogicalAttributeDraftViewModel> AvailableAttributes => SelectedIdentifier is { } id
        ? Attributes.Where(a => id.Members.All(m => m.Id != a.Id)).ToList() : [];
    /// <summary>可恢复错误，显示时保留原草稿。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasError))] private string _errorText = "";
    /// <summary>是否显示错误。</summary>
    public bool HasError => ErrorText.Length > 0;

    partial void OnNameChanged(string value) => Changed();
    partial void OnCodeChanged(string value) => Changed();
    partial void OnCommentChanged(string value) => Changed();
    partial void OnSelectedIdentifierChanged(LogicalIdentifierDraftViewModel? value)
    {
        SelectedMember = value?.Members.FirstOrDefault();
        RefreshChoices();
    }

    /// <summary>从已应用的快照重建所有行并保留编辑位置。</summary>
    private void Load(string? attributeId, string? identifierId)
    {
        Name = _source.DisplayName;
        Code = _source.Code;
        Comment = _source.Comment;
        _reuseSources.Clear();
        _externalReusedRows.Clear();
        foreach (var row in Attributes) row.PropertyChanged -= AttributeChanged;
        foreach (var id in Identifiers) id.PropertyChanged -= IdentifierChanged;
        Attributes.Clear();
        Identifiers.Clear();
        foreach (var a in _source.Attributes)
        {
            var row = new LogicalAttributeDraftViewModel(a);
            row.PropertyChanged += AttributeChanged;
            Attributes.Add(row);
        }
        foreach (var i in _source.Identifiers) AttachIdentifier(i);
        SelectedAttribute = Attributes.FirstOrDefault(a => a.Id == attributeId) ?? Attributes.FirstOrDefault();
        RefreshSources();
        SelectedIdentifier = Identifiers.FirstOrDefault(i => i.Id == identifierId) ?? Identifiers.FirstOrDefault();
        SyncMarkers();
    }

    /// <summary>接入单个标识符草稿的变更通知。</summary>
    private LogicalIdentifierDraftViewModel AttachIdentifier(LogicalIdentifier value)
    {
        var id = new LogicalIdentifierDraftViewModel(value, Attributes);
        id.PropertyChanged += IdentifierChanged;
        Identifiers.Add(id);
        return id;
    }

    /// <summary>从属性页勾选主标识，直接更新实际标识符成员。</summary>
    private void AttributeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_syncing && e.PropertyName == nameof(LogicalAttributeDraftViewModel.IsPrimary) && sender is LogicalAttributeDraftViewModel row)
        {
            var primary = Identifiers.FirstOrDefault(i => i.IsPrimary);
            if (primary == null && row.IsPrimary)
                primary = AttachIdentifier(new LogicalIdentifier { Name = NextName("Identifier_", Identifiers.Select(i => i.Name)), IsPrimary = true });
            if (primary != null)
            {
                var existing = primary.Members.FirstOrDefault(m => m.Id == row.Id);
                if (row.IsPrimary && existing == null) { primary.Members.Add(new(row.Id, row)); row.Mandatory = true; }
                if (!row.IsPrimary && existing != null)
                {
                    primary.Members.Remove(existing);
                    if (primary.Members.Count == 0) DeleteIdentifier(primary);
                }
                if (SelectedIdentifier == primary) SelectedMember = primary.Members.FirstOrDefault();
            }
            RefreshChoices();
            SyncMarkers();
        }
        Changed();
    }

    /// <summary>选择新的主标识时，先前的主标识转为备用，完整保留其成员。</summary>
    private void IdentifierChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LogicalIdentifierDraftViewModel.IsPrimary))
        {
            if (sender is LogicalIdentifierDraftViewModel { IsPrimary: true } selected)
            {
                foreach (var other in Identifiers.Where(i => i != selected)) other.IsPrimary = false;
                foreach (var member in selected.Members) if (member.Attribute != null) member.Attribute.Mandatory = true;
            }
            SyncMarkers();
        }
        Changed();
    }

    private void SyncMarkers()
    {
        _syncing = true;
        try
        {
            var members = Identifiers.Where(i => i.IsPrimary).SelectMany(i => i.Members).Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var a in Attributes) a.IsPrimary = members.Contains(a.Id);
        }
        finally { _syncing = false; }
        Changed();
    }

    /// <summary>可复用属性来自当前模型的其他实体以及其他已打开的逻辑模型。相同定义只展示一次，排除主标识。</summary>
    public IReadOnlyList<LogicalReusableAttributeItem> ReusableAttributes
    {
        get
        {
            var query = ReuseSearch.Trim();
            var existingCodes = Attributes.Select(a => a.Code.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var local = _session.Document.LogicalEntities
                .Where(e => e.Id != _source.Id)
                .SelectMany(e => e.Attributes
                    .Where(a => !e.Identifiers.Any(i => i.IsPrimary && i.AttributeIds.Contains(a.Id)))
                    .Select(a => new LogicalReusableAttributeItem(a, true, _session.Document.DisplayName, e.DisplayName)))
                .Where(item => !existingCodes.Contains(item.Code)
                    && (item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) || item.Code.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .DistinctBy(item => item.Attribute.SharedDefinitionId ?? item.Attribute.Id);

            var external = _externalModels
                .SelectMany(m => m.LogicalEntities.SelectMany(e => e.Attributes
                    .Where(a => !e.Identifiers.Any(i => i.IsPrimary && i.AttributeIds.Contains(a.Id)))
                    .Select(a => new LogicalReusableAttributeItem(a, false, m.DisplayName, e.DisplayName))))
                .Where(item => !existingCodes.Contains(item.Code)
                    && (item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) || item.Code.Contains(query, StringComparison.OrdinalIgnoreCase)))
                .DistinctBy(item => $"{item.SourceModelName}|{item.Attribute.SharedDefinitionId ?? item.Attribute.Id}");

            return local.Concat(external).ToList();
        }
    }

    /// <summary>支持业务名与物理代码的即时筛选。</summary>
    [ObservableProperty] private string _reuseSearch = "";
    /// <summary>选择的来源属性，提交前不改变其他实体。</summary>
    [ObservableProperty] private LogicalReusableAttributeItem? _reuseSource;
    private readonly Dictionary<string, string> _reuseSources = [];
    partial void OnReuseSearchChanged(string value) => RefreshSources();

    /// <summary>更新结果，不能把上一次检索的选择绑定到不相关的行。</summary>
    private void RefreshSources()
    {
        var selected = ReuseSource;
        OnPropertyChanged(nameof(ReusableAttributes));
        var matches = ReusableAttributes;
        ReuseSource = matches.FirstOrDefault(a => selected != null && a.IsLocal == selected.IsLocal && a.Attribute.Id == selected.Attribute.Id) ?? matches.FirstOrDefault();
    }

    /// <summary>手工选择来源时保留新行自己的身份，支持同模型共享以及跨已打开逻辑模型复用。</summary>
    [RelayCommand]
    private void ReuseAttribute()
    {
        if (!AllowReuse || ReuseSource is not { } selected) return;
        var source = selected.Attribute;
        var copy = source.Clone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.SourceObjectId = null;
        if (!selected.IsLocal) copy.SharedDefinitionId = null;
        var row = new LogicalAttributeDraftViewModel(copy);
        row.PropertyChanged += AttributeChanged;
        Attributes.Add(row);
        if (selected.IsLocal) _reuseSources[row.Id] = source.Id;
        else _externalReusedRows.Add(row.Id);
        SelectedAttribute = row;
        RefreshChoices();
        Changed();
    }

    private void RefreshChoices()
    {
        RefreshSources();
        var before = AvailableAttribute;
        OnPropertyChanged(nameof(AvailableAttributes));
        var choices = AvailableAttributes;
        AvailableAttribute = choices.FirstOrDefault(a => a.Id == before?.Id) ?? choices.FirstOrDefault();
    }

    private void Changed() => ApplyCommand.NotifyCanExecuteChanged();
    /// <summary>当前模型的复用策略由工具菜单统一管理。</summary>
    public bool AllowReuse => _session.Document.AllowDataItemReuse;

    private bool HasChanges() => Name != _source.DisplayName || Code != _source.Code || Comment != _source.Comment
        || Attributes.Any(a => a.HasChanges) || Identifiers.Any(i => i.HasChanges)
        || !Attributes.Select(a => a.Id).SequenceEqual(_source.Attributes.Select(a => a.Id))
        || !Identifiers.Select(i => i.Id).SequenceEqual(_source.Identifiers.Select(i => i.Id));
    private static string NextName(string prefix, IEnumerable<string> existing)
    {
        var used = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int number = 1;
        while (used.Contains(prefix + number)) number++;
        return prefix + number;
    }

    /// <summary>追加实体属性，保留模型可用的默认逻辑类型。</summary>
    [RelayCommand] private void AddAttribute()
    {
        string name = NextName("Attribute_", Attributes.Select(a => a.Code));
        var row = new LogicalAttributeDraftViewModel(new LogicalAttribute { Code = name, DisplayName = name });
        row.PropertyChanged += AttributeChanged;
        Attributes.Add(row);
        SelectedAttribute = row;
        RefreshChoices();
        Changed();
    }

    /// <summary>删除属性并解除所有主/备用标识中的引用，防止悬空成员。</summary>
    [RelayCommand] private void RemoveAttribute()
    {
        if (SelectedAttribute is not { } row) return;
        int index = Attributes.IndexOf(row);
        row.PropertyChanged -= AttributeChanged;
        Attributes.RemoveAt(index);
        SelectedAttribute = Attributes.Count == 0 ? null : Attributes[Math.Min(index, Attributes.Count - 1)];
        foreach (var ident in Identifiers.ToArray())
        {
            bool contained = false;
            foreach (var member in ident.Members.Where(m => m.Id == row.Id).ToArray()) { ident.Members.Remove(member); contained = true; }
            if (contained && ident.Members.Count == 0) DeleteIdentifier(ident);
        }
        if (SelectedMember?.Id == row.Id) SelectedMember = SelectedIdentifier?.Members.FirstOrDefault();
        RefreshChoices();
        SyncMarkers();
    }

    /// <summary>在标识符页追加定义，实体无任何标识符时新行默认为主标识。</summary>
    [RelayCommand] private void AddIdentifier()
    {
        SelectedIdentifier = AttachIdentifier(new LogicalIdentifier
        {
            Name = NextName("Identifier_", Identifiers.Select(i => i.Name)), IsPrimary = Identifiers.Count == 0
        });
        Changed();
    }

    /// <summary>删除选中标识符，不删除实体属性。</summary>
    [RelayCommand] private void RemoveIdentifier()
    {
        if (SelectedIdentifier is not { } id) return;
        DeleteIdentifier(id);
        SyncMarkers();
    }

    private void DeleteIdentifier(LogicalIdentifierDraftViewModel id)
    {
        int index = Identifiers.IndexOf(id);
        bool selected = SelectedIdentifier == id;
        id.PropertyChanged -= IdentifierChanged;
        Identifiers.RemoveAt(index);
        if (selected) SelectedIdentifier = Identifiers.Count == 0 ? null : Identifiers[Math.Min(index, Identifiers.Count - 1)];
    }

    /// <summary>增加有序成员，标识符使用的属性自动成为必填。</summary>
    [RelayCommand] private void AddMember()
    {
        if (SelectedIdentifier is not { } id || AvailableAttribute is not { } a || id.Members.Any(m => m.Id == a.Id)) return;
        var member = new LogicalIdentifierMemberViewModel(a.Id, a);
        id.Members.Add(member);
        a.Mandatory = true;
        SelectedMember = member;
        RefreshChoices();
        SyncMarkers();
    }

    /// <summary>仅解除当前标识符的成员关系，不影响其他标识符。</summary>
    [RelayCommand] private void RemoveMember()
    {
        if (SelectedIdentifier is not { } id || SelectedMember is not { } member) return;
        int index = id.Members.IndexOf(member);
        if (index < 0) return;
        id.Members.RemoveAt(index);
        SelectedMember = id.Members.Count == 0 ? null : id.Members[Math.Min(index, id.Members.Count - 1)];
        RefreshChoices();
        SyncMarkers();
    }

    /// <summary>改变复合标识符内的属性顺序。</summary>
    [RelayCommand] private void MoveMember(string direction)
    {
        if (SelectedIdentifier is not { } id || SelectedMember is not { } member) return;
        int from = id.Members.IndexOf(member), to = direction == "up" ? from - 1 : from + 1;
        if (from < 0 || to < 0 || to >= id.Members.Count) return;
        id.Members.Move(from, to);
        SelectedMember = member;
        Changed();
    }

    /// <summary>提交并保留当前窗口和编辑位置。</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))] private void Apply() => TryApply();
    /// <summary>确认成功后关闭。</summary>
    [RelayCommand] private void Accept() { if (TryApply()) _close(); }
    /// <summary>释放自上次应用后未保存的修改。</summary>
    [RelayCommand] private void Cancel() => _close();

    private bool TryApply()
    {
        if (!HasChanges()) return true;
        ErrorText = "";
        if (!ReferenceEquals(_session.Document.FindLogicalEntity(_source.Id), _source))
        { ErrorText = "逻辑实体已在其他操作中改变，请取消并重新打开。"; return false; }
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Code)) ErrorText = "实体名称和代码不能为空。";
        else if (_session.Document.LogicalEntities.Any(e => e.Id != _source.Id && string.Equals(e.Code, Code.Trim(), StringComparison.OrdinalIgnoreCase)))
            ErrorText = $"逻辑实体代码“{Code}”重复。";
        else if (IsUniqueCodeEnforced() && !string.Equals(Code.Trim(), _source.Code, StringComparison.OrdinalIgnoreCase)
            && FindExternalLogicalEntityConflict(Code.Trim()) is { } externalEntityModel)
            ErrorText = $"逻辑实体代码“{Code.Trim()}”已在模型“{externalEntityModel}”中存在。当前已开启全局代码唯一，请修改代码或在「设置」中关闭全局代码唯一。";
        if (HasError) { SelectedTab = 0; return false; }
        HashSet<string> codes = new(StringComparer.OrdinalIgnoreCase);
        bool enforceUnique = IsUniqueCodeEnforced();
        var originalCodes = _source.Attributes.ToDictionary(a => a.Id, a => a.Code, StringComparer.Ordinal);
        foreach (var a in Attributes)
        {
            ErrorText = a.Validate() ?? "";
            if (!HasError && !codes.Add(a.Code.Trim())) ErrorText = $"属性代码“{a.Code}”重复。";
            else if (!HasError && enforceUnique && !_reuseSources.ContainsKey(a.Id) && !_externalReusedRows.Contains(a.Id)
                && (!originalCodes.TryGetValue(a.Id, out var oldCode) || !string.Equals(oldCode, a.Code.Trim(), StringComparison.OrdinalIgnoreCase))
                && FindAttributeCodeConflict(a.Code.Trim()) is { } conflictOwner)
                ErrorText = $"属性代码“{a.Code.Trim()}”已在「{conflictOwner}」中存在。当前已开启全局代码唯一，请通过「复用属性」引入，或在「设置」中关闭全局代码唯一。";
            if (HasError) { SelectedTab = 1; SelectedAttribute = a; return false; }
        }
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (var id in Identifiers)
        {
            if (string.IsNullOrWhiteSpace(id.Name)) ErrorText = "标识符名称不能为空。";
            else if (!names.Add(id.Name.Trim())) ErrorText = $"标识符名称“{id.Name}”重复。";
            else if (id.IsPrimary && Identifiers.Count(i => i.IsPrimary) > 1) ErrorText = "实体最多只能有一个主标识符。";
            else if (id.Members.Count == 0) ErrorText = $"标识符“{id.Name}”至少需要一个属性。";
            else if (id.Members.Select(m => m.Id).Distinct().Count() != id.Members.Count) ErrorText = $"标识符“{id.Name}”中有重复属性。";
            else if (id.Members.Any(m => m.IsMissing || m.Attribute?.Mandatory == false)) ErrorText = $"标识符“{id.Name}”的成员必须是实体中存在的必填属性。";
            if (HasError) { SelectedIdentifier = id; SelectedTab = 2; return false; }
        }
        try
        {
            string? attributeId = SelectedAttribute?.Id, identifierId = SelectedIdentifier?.Id;
            _session.ExecuteEdit($"编辑逻辑实体 {Code.Trim()}", doc =>
            {
                var entity = doc.FindLogicalEntity(_source.Id)!;
                entity.DisplayName = Name.Trim();
                entity.Code = Code.Trim();
                entity.Comment = Comment ?? "";
                entity.Attributes = Attributes.Select(a => a.ToAttribute()).ToList();
                entity.Identifiers = Identifiers.Select(i => i.ToIdentifier()).ToList();
                LogicalDefinitionReuse.Synchronize(entity, _source, doc.LogicalEntities, AllowReuse && enforceUnique, _reuseSources, uniqueCode: false);
            });
            _source = _session.Document.FindLogicalEntity(_source.Id)!;
            Load(attributeId, identifierId);
            OnPropertyChanged(nameof(Title));
            return true;
        }
        catch (InvalidOperationException ex) { ErrorText = ex.Message; return false; }
    }

    /// <summary>判断当前逻辑模型编辑是否需要强制代码唯一（优先受全局设置控制）。</summary>
    /// <returns>需要禁止手工重复代码时返回 <c>true</c>。</returns>
    private bool IsUniqueCodeEnforced() => _enforceUniqueCodes?.Invoke() ?? _session.Document.UniqueDataItemCode;

    /// <summary>检查逻辑实体代码是否与其他已打开逻辑模型中的实体冲突。</summary>
    /// <param name="code">待检查的实体代码。</param>
    /// <returns>冲突模型名称；无冲突时返回空。</returns>
    private string? FindExternalLogicalEntityConflict(string code)
    {
        foreach (var model in _externalModels)
        {
            if (model.LogicalEntities.Any(e => string.Equals(e.Code, code, StringComparison.OrdinalIgnoreCase)))
                return model.DisplayName;
        }
        return null;
    }

    /// <summary>检查属性代码是否与当前模型其他实体或其他已打开逻辑模型的属性冲突。</summary>
    /// <param name="code">待检查的属性代码。</param>
    /// <returns>冲突来源位置描述；无冲突时返回空。</returns>
    private string? FindAttributeCodeConflict(string code)
    {
        foreach (var entity in _session.Document.LogicalEntities.Where(e => e.Id != _source.Id))
        {
            if (entity.Attributes.Any(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase)))
                return $"当前模型 / {entity.DisplayName} ({entity.Code})";
        }
        foreach (var model in _externalModels)
        {
            foreach (var entity in model.LogicalEntities)
            {
                if (entity.Attributes.Any(a => string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase)))
                    return $"{model.DisplayName} / {entity.DisplayName} ({entity.Code})";
            }
        }
        return null;
    }
}
