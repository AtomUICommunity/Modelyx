using Modeling.ModelXml.Parsing;
using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Sessions;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>CDM 实体属性窗口，常规和有序属性页共享草稿，确定或应用时以一次命令提交。</summary>
public sealed partial class ConceptualEntityPropertiesViewModel : ObservableObject
{
    private readonly DocumentSession _session;
    private readonly Action _close;
    private readonly IReadOnlyList<ModelDocument> _externalModels;
    private readonly Func<bool>? _enforceUniqueCodes;
    private ConceptualEntity _source;

    /// <summary>为当前文档中的实体建立草稿，按需定位属性标识或数据项标识。</summary>
    /// <param name="session">当前概念模型文档会话。</param>
    /// <param name="entity">待编辑的概念实体快照。</param>
    /// <param name="attributeId">可选的初始定位属性标识或数据项标识。</param>
    /// <param name="close">关闭属性窗口的回调。</param>
    /// <param name="externalModels">同一工作区中其他已打开的模型文档，供跨模型复用与全局代码唯一校验使用。</param>
    /// <param name="enforceUniqueCodes">读取工作区全局代码唯一开关的委托。</param>
    public ConceptualEntityPropertiesViewModel(
        DocumentSession session,
        ConceptualEntity entity,
        string? attributeId,
        Action close,
        IReadOnlyList<ModelDocument>? externalModels = null,
        Func<bool>? enforceUniqueCodes = null)
    {
        _session = session;
        _source = entity;
        _close = close;
        _externalModels = externalModels ?? [];
        _enforceUniqueCodes = enforceUniqueCodes;
        _name = entity.DisplayName;
        _code = entity.Code;
        _generated = entity.Generated;
        _comment = entity.Comment;
        _linkNameAndCode = entity.DisplayName == entity.Code;
        LoadAttributes(attributeId);
        SelectedTab = attributeId == null ? 0 : 1;
    }

    /// <summary>新增或复制属性行时通知视图将焦点定位并全选到对应行的名称输入框。</summary>
    public event Action<ConceptualAttributeDraftViewModel>? FocusRowRequested;

    /// <summary>显示正在编辑的已保存实体名称和代码。</summary>
    public string Title => Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("实体"), $"{_source.DisplayName} ({_source.Code})");

    /// <summary>有序属性列表；列表变更在提交前只影响本窗口。</summary>
    public ObservableCollection<ConceptualAttributeDraftViewModel> Attributes { get; } = [];

    /// <summary>按快速搜索关键词过滤后的属性视图列表，保持与 <see cref="Attributes"/> 顺序一致。</summary>
    public ObservableCollection<ConceptualAttributeDraftViewModel> FilteredAttributes { get; } = [];

    /// <summary>当前实体包含的属性总数，用于在左侧页签上展示徽标。</summary>
    public int AttributeCount => Attributes.Count;

    /// <summary>是否有尚未应用到模型的草稿改动。</summary>
    public bool HasUnsavedDraft => HasChanges();

    /// <summary>是否处于展开全宽模式。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DialogMaxWidth)), NotifyPropertyChangedFor(nameof(DialogMaxHeight)), NotifyPropertyChangedFor(nameof(ExpandButtonLabel))]
    private bool _isExpanded;

    /// <summary>弹窗当前最大宽度；默认放宽至 1240 防止长物理代码截断，展开后填满工作台。</summary>
    public double DialogMaxWidth => IsExpanded ? double.PositiveInfinity : 1240;

    /// <summary>弹窗当前最大高度；默认 780，展开后填满工作台。</summary>
    public double DialogMaxHeight => IsExpanded ? double.PositiveInfinity : 780;

    /// <summary>展开/还原按钮文案。</summary>
    public string ExpandButtonLabel => IsExpanded ? "还原尺寸" : "展开全宽";

    /// <summary>是否存在未应用改动时的防误关闭内联确认条。</summary>
    [ObservableProperty] private bool _isCloseConfirmOpen;

    /// <summary>顶部「复用数据项」弹出式速搜浮层是否展开。</summary>
    [ObservableProperty] private bool _isReusePopupOpen;

    /// <summary>表格顶部快速筛选关键词，按字段名称或物理代码实时过滤。</summary>
    [ObservableProperty] private string _attributeFilter = "";

    partial void OnAttributeFilterChanged(string value) => RefreshFilteredAttributes();

    /// <summary>实体业务名称。</summary>
    [ObservableProperty] private string _name;

    /// <summary>实体代码。</summary>
    [ObservableProperty] private string _code;

    /// <summary>实体备注。</summary>
    [ObservableProperty] private string _comment;

    /// <summary>开启时使名称和代码保持同步。</summary>
    [ObservableProperty] private bool _linkNameAndCode;

    /// <summary>常规为 0，属性为 1。</summary>
    [ObservableProperty] private int _selectedTab;

    /// <summary>聚焦或需要修复的属性行。</summary>
    [ObservableProperty,
     NotifyPropertyChangedFor(nameof(HasSelectedAttribute)),
     NotifyPropertyChangedFor(nameof(MissingItemNotice)),
     NotifyPropertyChangedFor(nameof(ReuseLabel)),
     NotifyPropertyChangedFor(nameof(CanShowReuseEntry)),
     NotifyPropertyChangedFor(nameof(SelectedAttributeHeader)),
     NotifyPropertyChangedFor(nameof(SelectedAttributeTypeHint))]
    private ConceptualAttributeDraftViewModel? _selectedAttribute;

    /// <summary>选中行后允许删除、移动和编辑详细信息。</summary>
    public bool HasSelectedAttribute => SelectedAttribute is not null;

    /// <summary>底部上下文详情卡标题，明确标出当前正在编辑的属性名称与代码。</summary>
    public string SelectedAttributeHeader => SelectedAttribute is { } row
        ? $"{(string.IsNullOrWhiteSpace(row.Name) ? "未命名字段" : row.Name)} ({(string.IsNullOrWhiteSpace(row.Code) ? "-" : row.Code)})"
        : "";

    /// <summary>根据当前选中字段的数据类型生成动态参数提示。</summary>
    public string SelectedAttributeTypeHint => SelectedAttribute is not { } row ? ""
        : (!row.SelectedType.HasLength && !row.SelectedType.HasPrecision && !row.SelectedType.IsCustom)
            ? $"{row.SelectedType.Label} 无需长度/精度参数，已自动隐藏以释放注释空间"
            : $"当前类型：{row.SelectedType.Label}";

    /// <summary>仅在引用已失效时显示修复提示。</summary>
    public string MissingItemNotice => SelectedAttribute is { IsMissing: true } row
        ? $"缺少数据项 {row.DataItemId}，可点击「复用数据项」选择有效数据项替换引用。" : "";

    /// <summary>当允许复用或当前选中行存在失效引用时显示复用入口。</summary>
    public bool CanShowReuseEntry => AllowReuse || SelectedAttribute?.IsMissing == true;

    /// <summary>可复用的数据项列表：合并当前模型与其他已打开概念模型的数据项。</summary>
    public IReadOnlyList<ConceptualReusableDataItem> ReusableItems
    {
        get
        {
            var query = ReuseSearch.Trim();
            var usedIds = Attributes.Select(a => a.DataItemId).ToHashSet();
            var usedCodes = Attributes.Select(a => a.Code.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // 收集本模型中各数据项对应的实体名称与主键占用状态。
            var localPrimaryIds = new HashSet<string>();
            var localOwners = new Dictionary<string, List<string>>();
            foreach (var entity in _session.Document.ConceptualEntities.Where(e => e.Id != _source.Id))
            {
                foreach (var attr in entity.Attributes)
                {
                    if (attr.IsPrimaryIdentifier) localPrimaryIds.Add(attr.DataItemId);
                    if (!localOwners.TryGetValue(attr.DataItemId, out var list))
                        localOwners[attr.DataItemId] = list = [];
                    if (list.Count < 2) list.Add(entity.DisplayName);
                }
            }

            var results = new List<ConceptualReusableDataItem>();
            foreach (var item in _session.Document.DataItems)
            {
                if (usedIds.Contains(item.Id)) continue;
                if (!AllowReuse && SelectedAttribute?.IsMissing != true) continue;
                if (localPrimaryIds.Contains(item.Id)) continue;
                if (!MatchesQuery(item, query)) continue;
                string ownerSummary = localOwners.TryGetValue(item.Id, out var owners) ? string.Join("、", owners) : "";
                results.Add(new ConceptualReusableDataItem(item, isLocal: true, _session.Document.DisplayName, ownerSummary));
            }

            // 跨模型复用：检索工作区中其他已打开概念模型的数据项（排除已在当前实体中使用的代码）。
            if (AllowReuse || SelectedAttribute?.IsMissing == true)
            {
                var seenExternalCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var model in _externalModels)
                {
                    var modelOwners = new Dictionary<string, string>();
                    foreach (var entity in model.ConceptualEntities)
                    {
                        foreach (var attr in entity.Attributes)
                            modelOwners.TryAdd(attr.DataItemId, entity.DisplayName);
                    }
                    foreach (var item in model.DataItems)
                    {
                        if (usedCodes.Contains(item.Code.Trim())) continue;
                        if (!MatchesQuery(item, query)) continue;
                        string key = $"{model.DisplayName}|{item.Code}";
                        if (!seenExternalCodes.Add(key)) continue;
                        modelOwners.TryGetValue(item.Id, out var ownerName);
                        results.Add(new ConceptualReusableDataItem(item, isLocal: false, model.DisplayName, ownerName ?? ""));
                    }
                }
            }
            return results;
        }
    }

    /// <summary>按名称或代码检索，筛选本身不改变实体草稿。</summary>
    [ObservableProperty] private string _reuseSearch = "";

    partial void OnReuseSearchChanged(string value) => RefreshReusableItems(notifyEdited: false);

    /// <summary>用户准备用于新增或修复绑定的数据项。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReuseItem))]
    private ConceptualReusableDataItem? _selectedDataItem;

    /// <summary>是否有可复用的数据项。</summary>
    public bool CanReuseItem => SelectedDataItem is not null;

    /// <summary>修复悬空绑定时保留该行标识，否则追加属性。</summary>
    public string ReuseLabel => SelectedAttribute?.IsMissing == true ? "替换无效引用" : "复用数据项";

    /// <summary>校验或权限错误留在窗口中，允许用户修改草稿再提交。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasError))]
    private string _errorText = "";

    /// <summary>是否有待显示的错误。</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    /// <summary>当唯一代码校验拦截到冲突且存在可复用源时，提供一键改用复用的候选。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasConflictReusableItem))]
    private ConceptualReusableDataItem? _conflictReusableItem;

    /// <summary>是否可以展示「一键复用该数据项」快捷按钮。</summary>
    public bool HasConflictReusableItem => ConflictReusableItem is not null;

    private ConceptualAttributeDraftViewModel? _conflictRow;

    partial void OnNameChanged(string value)
    {
        if (LinkNameAndCode) Code = value;
        NotifyEdited();
    }

    partial void OnCodeChanged(string value) => NotifyEdited();

    /// <summary>是否参与物理表生成。</summary>
    [ObservableProperty] private bool _generated;

    partial void OnGeneratedChanged(bool value) => NotifyEdited();
    partial void OnCommentChanged(string value) => NotifyEdited();
    partial void OnLinkNameAndCodeChanged(bool value) { if (value) Code = Name; }

    /// <summary>从当前实体重新加载行对象，并保持刚刚编辑的属性选中。</summary>
    private void LoadAttributes(string? targetId)
    {
        foreach (var row in Attributes) row.PropertyChanged -= AttributeChanged;
        Attributes.Clear();
        foreach (var attribute in _source.Attributes)
        {
            var row = new ConceptualAttributeDraftViewModel(attribute, _session.Document.FindDataItem(attribute.DataItemId));
            row.PropertyChanged += AttributeChanged;
            Attributes.Add(row);
        }
        ReindexAttributes();
        RefreshFilteredAttributes();
        SelectedAttribute = Attributes.FirstOrDefault(a => a.Id == targetId || a.DataItemId == targetId) ?? Attributes.FirstOrDefault();
        RefreshReusableItems(notifyEdited: false);
        NotifyEdited();
    }

    /// <summary>刷新所有行的 1 基序号及总数显示。</summary>
    private void ReindexAttributes()
    {
        for (int i = 0; i < Attributes.Count; i++)
            Attributes[i].RowNumber = i + 1;
        OnPropertyChanged(nameof(AttributeCount));
    }

    /// <summary>根据快速过滤关键词重建可视行集合，不改变底层有序草稿。</summary>
    private void RefreshFilteredAttributes()
    {
        string query = AttributeFilter.Trim();
        FilteredAttributes.Clear();
        foreach (var row in Attributes)
        {
            if (query.Length == 0
                || row.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || row.Code.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                FilteredAttributes.Add(row);
            }
        }
    }

    /// <summary>清单变化后更新数据项选择器，优先保持原有选择。</summary>
    private void RefreshReusableItems(bool notifyEdited = true)
    {
        var previous = SelectedDataItem;
        OnPropertyChanged(nameof(ReusableItems));
        var items = ReusableItems;
        SelectedDataItem = items.FirstOrDefault(i => previous != null && i.IsLocal == previous.IsLocal && i.DataItem.Id == previous.DataItem.Id)
            ?? items.FirstOrDefault();
        if (notifyEdited) NotifyEdited();
    }

    /// <summary>监听行内编辑，清除旧的校验高亮并实时更新详情卡标题与保存状态。</summary>
    private void AttributeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is ConceptualAttributeDraftViewModel row)
        {
            if (e.PropertyName != nameof(ConceptualAttributeDraftViewModel.HasValidationError)
                && e.PropertyName != nameof(ConceptualAttributeDraftViewModel.RowNumber)
                && row.HasValidationError)
            {
                row.HasValidationError = false;
            }
            if (ReferenceEquals(row, SelectedAttribute)
                && e.PropertyName is nameof(row.Name) or nameof(row.Code) or nameof(row.SelectedType))
            {
                OnPropertyChanged(nameof(SelectedAttributeHeader));
                OnPropertyChanged(nameof(SelectedAttributeTypeHint));
            }
        }
        NotifyEdited();
    }

    private void NotifyEdited()
    {
        ApplyCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasUnsavedDraft));
        if (!HasChanges() && IsCloseConfirmOpen) IsCloseConfirmOpen = false;
    }

    /// <summary>当前模型的复用策略由工具菜单统一管理。</summary>
    public bool AllowReuse => _session.Document.AllowDataItemReuse;

    /// <summary>判断当前是否启用代码唯一（优先读取工作区全局设置，默认开启）。</summary>
    private bool IsUniqueCodeEnforced() => _enforceUniqueCodes?.Invoke() ?? _session.Document.UniqueDataItemCode;

    private bool HasChanges() => Name != _source.DisplayName || Code != _source.Code || Comment != _source.Comment || Generated != _source.Generated
        || Attributes.Any(a => a.HasChanges) || !Attributes.Select(a => (a.Id, a.DataItemId)).SequenceEqual(_source.Attributes.Select(a => (a.Id, a.DataItemId)));

    /// <summary>切换弹窗展开全宽与标准宽屏尺寸。</summary>
    [RelayCommand]
    private void ToggleExpand() => IsExpanded = !IsExpanded;

    /// <summary>切换「复用数据项」弹出式速搜浮层。</summary>
    [RelayCommand]
    private void ToggleReusePopup()
    {
        IsReusePopupOpen = !IsReusePopupOpen;
        if (IsReusePopupOpen) RefreshReusableItems(notifyEdited: false);
    }

    /// <summary>在当前行前插入或在末端追加属性和配套数据项，并请求自动聚焦新行名称框。</summary>
    [RelayCommand]
    private void AddAttribute(string? position)
    {
        string name = GenerateUniqueAttributeCode("Attribute_");
        var item = new DataItem { Code = name, DisplayName = name, LogicalType = LogicalDataType.NVarChar, Length = 50 };
        var row = new ConceptualAttributeDraftViewModel(new ConceptualAttribute { DataItemId = item.Id }, item, isNewItem: true);
        row.PropertyChanged += AttributeChanged;
        int index = position == "insert" && SelectedAttribute != null ? Attributes.IndexOf(SelectedAttribute) : Attributes.Count;
        Attributes.Insert(index, row);
        ReindexAttributes();
        if (!string.IsNullOrWhiteSpace(AttributeFilter)) AttributeFilter = "";
        else RefreshFilteredAttributes();
        SelectedAttribute = row;
        NotifyEdited();
        FocusRowRequested?.Invoke(row);
    }

    /// <summary>复制当前选中的属性行并自动生成不冲突的新代码，便于快速录入相似字段。</summary>
    [RelayCommand]
    private void DuplicateAttribute()
    {
        if (SelectedAttribute is not { } source) return;
        string code = GenerateUniqueAttributeCode($"{source.Code.Trim()}_");
        var item = new DataItem
        {
            Code = code,
            DisplayName = string.IsNullOrWhiteSpace(source.Name) ? code : $"{source.Name}_副本",
            LogicalType = source.LogicalType,
            RawDataType = source.SelectedType.IsCustom ? source.CustomType
                : source.IsMax && source.SelectedType.SupportsMax ? source.SelectedType.Code + "max"
                : source.SelectedType.Code,
            Length = source.IsMax ? null : int.TryParse(source.Length, out int len) ? len : null,
            Precision = int.TryParse(source.Precision, out int prec) ? prec : null,
            Scale = int.TryParse(source.Scale, out int scale) ? scale : null,
            DefaultValue = source.DefaultValue,
            Comment = source.Comment
        };
        var row = new ConceptualAttributeDraftViewModel(
            new ConceptualAttribute { DataItemId = item.Id, IsMandatory = source.IsMandatory, IsPrimaryIdentifier = false },
            item,
            isNewItem: true);
        row.PropertyChanged += AttributeChanged;
        int index = Attributes.IndexOf(source) + 1;
        Attributes.Insert(index, row);
        ReindexAttributes();
        RefreshFilteredAttributes();
        SelectedAttribute = row;
        NotifyEdited();
        FocusRowRequested?.Invoke(row);
    }

    /// <summary>解除当前实体的属性绑定，数据字典及其他实体的绑定保留。</summary>
    [RelayCommand]
    private void RemoveAttribute()
    {
        if (SelectedAttribute is not { } row) return;
        int index = Attributes.IndexOf(row);
        row.PropertyChanged -= AttributeChanged;
        Attributes.RemoveAt(index);
        ReindexAttributes();
        RefreshFilteredAttributes();
        SelectedAttribute = Attributes.Count == 0 ? null : Attributes[Math.Min(index, Attributes.Count - 1)];
        RefreshReusableItems();
    }

    /// <summary>调整属性的显示与后续转换顺序。</summary>
    [RelayCommand]
    private void MoveAttribute(string direction)
    {
        if (SelectedAttribute is not { } row) return;
        int from = Attributes.IndexOf(row), to = direction == "up" ? from - 1 : from + 1;
        if (from >= 0 && to >= 0 && to < Attributes.Count) MoveAttributeTo(row, Attributes[to]);
    }

    /// <summary>将指定属性行移动到目标行位置，并同步序号与过滤视图。</summary>
    public void MoveAttributeTo(ConceptualAttributeDraftViewModel row, ConceptualAttributeDraftViewModel target)
    {
        int from = Attributes.IndexOf(row), to = Attributes.IndexOf(target);
        if (_session.IsReadOnly || from < 0 || to < 0 || from == to) return;
        Attributes.Move(from, to);
        ReindexAttributes();
        RefreshFilteredAttributes();
        SelectedAttribute = row;
        NotifyEdited();
    }

    /// <summary>从下拉或速搜浮层中一步选择并复用数据项，支持同模型共享与跨已打开模型复用。</summary>
    /// <param name="candidate">用户选中的可复用数据项；为空时回退到 <see cref="SelectedDataItem"/>。</param>
    [RelayCommand]
    private void PickReusableItem(ConceptualReusableDataItem? candidate)
    {
        var chosen = candidate ?? SelectedDataItem;
        if (chosen is null) return;
        if (chosen.IsLocal && Attributes.Any(a => a.DataItemId == chosen.DataItem.Id)) return;
        if (!chosen.IsLocal && Attributes.Any(a => string.Equals(a.Code.Trim(), chosen.Code.Trim(), StringComparison.OrdinalIgnoreCase))) return;

        ConceptualAttributeDraftViewModel row;
        if (chosen.IsLocal)
        {
            if (SelectedAttribute is { IsMissing: true } previous)
            {
                previous.PropertyChanged -= AttributeChanged;
                row = previous.Rebind(chosen.DataItem);
                Attributes[Attributes.IndexOf(previous)] = row;
            }
            else
            {
                row = new ConceptualAttributeDraftViewModel(new ConceptualAttribute { DataItemId = chosen.DataItem.Id }, chosen.DataItem, isNewItem: false, isExplicitlyReused: true);
                Attributes.Add(row);
            }
        }
        else
        {
            // 跨模型复用：克隆数据项到本模型并标记为显式复用，允许与来源模型保持相同代码。
            var cloned = chosen.DataItem.Clone();
            cloned.Id = Guid.NewGuid().ToString("N");
            cloned.SourceObjectId = null;
            if (SelectedAttribute is { IsMissing: true } previous)
            {
                previous.PropertyChanged -= AttributeChanged;
                row = previous.Rebind(cloned, isNewItem: true, reusedFromModel: chosen.SourceModelName);
                Attributes[Attributes.IndexOf(previous)] = row;
            }
            else
            {
                row = new ConceptualAttributeDraftViewModel(new ConceptualAttribute { DataItemId = cloned.Id }, cloned, isNewItem: true, isExplicitlyReused: true, reusedFromModel: chosen.SourceModelName);
                Attributes.Add(row);
            }
        }

        row.PropertyChanged += AttributeChanged;
        ReindexAttributes();
        if (!string.IsNullOrWhiteSpace(AttributeFilter)) AttributeFilter = "";
        else RefreshFilteredAttributes();
        SelectedAttribute = row;
        IsReusePopupOpen = false;
        ClearValidationErrors();
        RefreshReusableItems();
    }

    /// <summary>兼容旧版按钮绑定，委托至一步复用命令。</summary>
    [RelayCommand]
    private void ReuseDataItem() => PickReusableItem(SelectedDataItem);

    /// <summary>当唯一代码校验拦截到冲突时，一键将冲突行替换为复用已有数据项。</summary>
    [RelayCommand]
    private void ReuseConflictItem()
    {
        if (ConflictReusableItem is not { } candidate || _conflictRow is not { } row) return;
        int idx = Attributes.IndexOf(row);
        if (idx < 0) return;

        ConceptualAttributeDraftViewModel replaced;
        if (candidate.IsLocal)
        {
            replaced = row.Rebind(candidate.DataItem);
        }
        else
        {
            var cloned = candidate.DataItem.Clone();
            cloned.Id = Guid.NewGuid().ToString("N");
            cloned.SourceObjectId = null;
            replaced = row.Rebind(cloned, isNewItem: true, reusedFromModel: candidate.SourceModelName);
        }
        row.PropertyChanged -= AttributeChanged;
        replaced.PropertyChanged += AttributeChanged;
        Attributes[idx] = replaced;
        ReindexAttributes();
        RefreshFilteredAttributes();
        SelectedAttribute = replaced;
        ClearValidationErrors();
        RefreshReusableItems();
    }

    /// <summary>应用草稿并保留窗口。</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Apply() => TryApply();

    /// <summary>确认成功才关闭窗口。</summary>
    [RelayCommand]
    private void Accept() { if (TryApply()) _close(); }

    /// <summary>界面点击取消、关闭按钮或按 Esc 时调用：有未保存修改时展开内联防误关闭确认。</summary>
    [RelayCommand]
    private void RequestClose()
    {
        if (IsReusePopupOpen) { IsReusePopupOpen = false; return; }
        if (HasChanges() && !IsCloseConfirmOpen)
        {
            IsCloseConfirmOpen = true;
            return;
        }
        _close();
    }

    /// <summary>收起误关闭确认条并继续编辑。</summary>
    [RelayCommand]
    private void KeepEditing() => IsCloseConfirmOpen = false;

    /// <summary>直接取消自上次应用起尚未保存的编辑并关闭窗口。</summary>
    [RelayCommand]
    private void Cancel() => _close();

    /// <summary>清除所有行的错误高亮与冲突候选。</summary>
    private void ClearValidationErrors()
    {
        ErrorText = "";
        ConflictReusableItem = null;
        _conflictRow = null;
        foreach (var row in Attributes) row.HasValidationError = false;
    }

    /// <summary>对实体元数据与各行进行校验，执行全局代码唯一拦截，再由文档会话原子保存。</summary>
    private bool TryApply()
    {
        if (!HasChanges()) return true;
        ClearValidationErrors();
        IsCloseConfirmOpen = false;
        if (!ReferenceEquals(_source, _session.Document.FindConceptualEntity(_source.Id)))
        {
            ErrorText = "实体已在其他操作中改变。请取消并重新打开实体属性。";
            return false;
        }

        bool enforceUnique = IsUniqueCodeEnforced();
        var others = _session.Document.ConceptualEntities.Where(e => e.Id != _source.Id).ToList();
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Code))
            ErrorText = "实体名称和代码不能为空。";
        else if (others.Any(e => string.Equals(e.Code, Code.Trim(), StringComparison.OrdinalIgnoreCase)))
            ErrorText = $"实体代码“{Code.Trim()}”重复。";
        else if (enforceUnique && !string.Equals(Code.Trim(), _source.Code, StringComparison.OrdinalIgnoreCase)
            && FindExternalEntityCodeConflict(Code.Trim()) is { } externalEntityModel)
            ErrorText = $"实体代码“{Code.Trim()}”已在概念模型“{externalEntityModel}”中存在。当前已开启全局代码唯一，请修改代码或在「设置」中关闭全局代码唯一。";
        if (HasError) { SelectedTab = 0; return false; }

        HashSet<string> codes = new(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Attributes)
        {
            ErrorText = row.Validate() ?? "";
            if (!HasError && !codes.Add(row.Code.Trim()))
                ErrorText = $"实体中的属性代码“{row.Code.Trim()}”重复。";
            if (!HasError && enforceUnique && NeedsUniqueCodeCheck(row))
            {
                if (FindDuplicateDataItemConflict(row) is { } conflict)
                {
                    ErrorText = $"属性代码“{row.Code.Trim()}”已在「{conflict.Location}」中存在。当前已开启全局代码唯一，只能通过「⊕ 复用数据项」使用，或在「设置」中关闭全局代码唯一。";
                    ConflictReusableItem = conflict.ReusableCandidate;
                    _conflictRow = row;
                }
            }
            if (HasError)
            {
                row.HasValidationError = true;
                SelectedAttribute = row;
                SelectedTab = 1;
                return false;
            }
        }

        var revised = _source.Clone();
        revised.DisplayName = Name.Trim();
        revised.Code = Code.Trim();
        revised.Generated = Generated;
        revised.Comment = Comment ?? "";
        revised.Attributes = Attributes.Select(a => a.ToAttribute()).ToList();
        var dataItems = Attributes.Where(a => a.HasItemChanges).Select(a => a.ToDataItem()).ToList();
        try
        {
            string? selected = SelectedAttribute?.Id;
            _session.ApplyConceptualEntityProperties(revised, dataItems);
            _source = _session.Document.FindConceptualEntity(revised.Id)!;
            Name = _source.DisplayName;
            Code = _source.Code;
            Generated = _source.Generated;
            Comment = _source.Comment;
            LoadAttributes(selected);
            OnPropertyChanged(nameof(Title));
            return true;
        }
        catch (InvalidOperationException ex)
        {
            ErrorText = ex.Message;
            return false;
        }
    }

    /// <summary>判断某一行是否需要做全局代码唯一拦截（仅拦截非复用新建行及手工改码行，不阻塞历史已有未改动行）。</summary>
    private static bool NeedsUniqueCodeCheck(ConceptualAttributeDraftViewModel row)
    {
        if (row.IsExplicitlyReused)
        {
            // 若用户通过复用引入后又手动改了代码，仍需校验改后的新代码是否冲突。
            return !string.Equals(row.Code.Trim(), row.OriginalCode.Trim(), StringComparison.OrdinalIgnoreCase);
        }
        return row.IsNewItem || !string.Equals(row.Code.Trim(), row.OriginalCode.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>检查实体代码是否与工作区中其他已打开概念模型的实体代码冲突。</summary>
    private string? FindExternalEntityCodeConflict(string code)
    {
        foreach (var model in _externalModels)
        {
            if (model.ConceptualEntities.Any(e => string.Equals(e.Code, code, StringComparison.OrdinalIgnoreCase)))
                return model.DisplayName;
        }
        return null;
    }

    /// <summary>在当前模型和其他已打开概念模型中查找是否存在同名物理代码的数据项冲突，并返回可一键复用的候选项。</summary>
    private (string Location, ConceptualReusableDataItem? ReusableCandidate)? FindDuplicateDataItemConflict(ConceptualAttributeDraftViewModel row)
    {
        string targetCode = row.Code.Trim();
        var localPrimaryIds = _session.Document.ConceptualEntities
            .Where(e => e.Id != _source.Id)
            .SelectMany(e => e.Attributes)
            .Where(a => a.IsPrimaryIdentifier)
            .Select(a => a.DataItemId)
            .ToHashSet();

        var localMatch = _session.Document.DataItems.FirstOrDefault(i => i.Id != row.DataItemId
            && string.Equals(i.Code, targetCode, StringComparison.OrdinalIgnoreCase));
        if (localMatch is not null)
        {
            var owner = _session.Document.ConceptualEntities.FirstOrDefault(e => e.Attributes.Any(a => a.DataItemId == localMatch.Id));
            string location = owner is not null ? $"当前模型 / {owner.DisplayName}" : "当前模型数据项库";
            ConceptualReusableDataItem? candidate = AllowReuse && !localPrimaryIds.Contains(localMatch.Id)
                && Attributes.All(a => a.DataItemId != localMatch.Id)
                ? new ConceptualReusableDataItem(localMatch, true, _session.Document.DisplayName, owner?.DisplayName ?? "")
                : null;
            return (location, candidate);
        }

        foreach (var model in _externalModels)
        {
            var externalMatch = model.DataItems.FirstOrDefault(i => string.Equals(i.Code, targetCode, StringComparison.OrdinalIgnoreCase));
            if (externalMatch is not null)
            {
                var owner = model.ConceptualEntities.FirstOrDefault(e => e.Attributes.Any(a => a.DataItemId == externalMatch.Id));
                string location = owner is not null ? $"{model.DisplayName} / {owner.DisplayName}" : model.DisplayName;
                ConceptualReusableDataItem? candidate = AllowReuse
                    ? new ConceptualReusableDataItem(externalMatch, false, model.DisplayName, owner?.DisplayName ?? "")
                    : null;
                return (location, candidate);
            }
        }
        return null;
    }

    /// <summary>生成在当前实体、本模型及其他已打开概念模型中均不冲突的默认属性代码。</summary>
    private string GenerateUniqueAttributeCode(string prefix)
    {
        var used = Attributes.Select(a => a.Code)
            .Concat(_session.Document.DataItems.Select(i => i.Code))
            .Concat(_externalModels.SelectMany(m => m.DataItems.Select(i => i.Code)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        int number = 1;
        while (used.Contains($"{prefix}{number}")) number++;
        return $"{prefix}{number}";
    }

    private static bool MatchesQuery(DataItem item, string query) =>
        query.Length == 0
        || item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
        || item.Code.Contains(query, StringComparison.OrdinalIgnoreCase);
}
