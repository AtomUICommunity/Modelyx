using Modeling.ModelXml.Parsing;
using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Sessions;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>CDM 实体属性窗口，常规和有序属性页共享草稿，确定或应用时以一次命令提交。</summary>
public sealed partial class ConceptualEntityPropertiesViewModel : ObservableObject
{
    private readonly DocumentSession _session;
    private readonly Action _close;
    private ConceptualEntity _source;

    /// <summary>为当前文档中的实体建立草稿，按需定位属性标识或数据项标识。</summary>
    public ConceptualEntityPropertiesViewModel(DocumentSession session, ConceptualEntity entity, string? attributeId, Action close)
    {
        _session = session;
        _source = entity;
        _close = close;
        _name = entity.DisplayName;
        _code = entity.Code;
        _generated = entity.Generated;
        _comment = entity.Comment;
        _linkNameAndCode = entity.DisplayName == entity.Code;
        LoadAttributes(attributeId);
        SelectedTab = attributeId == null ? 0 : 1;
    }

    /// <summary>显示正在编辑的已保存实体名称和代码。</summary>
    public string Title => Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("实体"), $"{_source.DisplayName} ({_source.Code})");
    /// <summary>有序属性列表；列表变更在提交前只影响本窗口。</summary>
    public ObservableCollection<ConceptualAttributeDraftViewModel> Attributes { get; } = [];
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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedAttribute)), NotifyPropertyChangedFor(nameof(MissingItemNotice)), NotifyPropertyChangedFor(nameof(ReuseLabel))]
    private ConceptualAttributeDraftViewModel? _selectedAttribute;
    /// <summary>选中行后允许删除、移动和编辑详细信息。</summary>
    public bool HasSelectedAttribute => SelectedAttribute is not null;
    /// <summary>仅在引用已失效时显示修复提示。</summary>
    public string MissingItemNotice => SelectedAttribute is { IsMissing: true } row
        ? $"缺少数据项 {row.DataItemId}，可选择其他数据项替换引用。" : "";
    /// <summary>可复用的数据项不包含本实体已经使用的数据项。</summary>
    public IReadOnlyList<DataItem> ReusableItems
    {
        get
        {
            var query = ReuseSearch.Trim();
            var excluded = Attributes.Select(a => a.DataItemId).ToHashSet();
            foreach (var a in _session.Document.ConceptualEntities.Where(e => e.Id != _source.Id).SelectMany(e => e.Attributes))
                if (!AllowReuse || a.IsPrimaryIdentifier) excluded.Add(a.DataItemId);
            return _session.Document.DataItems.Where(i => !excluded.Contains(i.Id) &&
                (i.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) || i.Code.Contains(query, StringComparison.OrdinalIgnoreCase))).ToList();
        }
    }

    /// <summary>按名称或代码检索，零结果时清除旧选择。筛选本身不改变实体草稿。</summary>
    [ObservableProperty] private string _reuseSearch = "";
    partial void OnReuseSearchChanged(string value) => RefreshReusableItems();
    /// <summary>用户准备用于新增或修复绑定的数据项。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReuseItem))] private DataItem? _selectedDataItem;
    /// <summary>是否有可复用的数据项。</summary>
    public bool CanReuseItem => SelectedDataItem is not null;
    /// <summary>修复悬空绑定时保留该行标识，否则追加属性。</summary>
    public string ReuseLabel => SelectedAttribute?.IsMissing == true ? "替换无效引用" : "复用数据项";
    /// <summary>校验或权限错误留在窗口中，允许用户修改草稿再提交。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasError))] private string _errorText = "";
    /// <summary>是否有待显示的错误。</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    partial void OnNameChanged(string value)
    {
        if (LinkNameAndCode) Code = value;
        NotifyEdited();
    }
    partial void OnCodeChanged(string value) => NotifyEdited();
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
        SelectedAttribute = Attributes.FirstOrDefault(a => a.Id == targetId || a.DataItemId == targetId) ?? Attributes.FirstOrDefault();
        RefreshReusableItems();
    }

    /// <summary>清单变化后更新数据项选择器，优先保持原有选择。</summary>
    private void RefreshReusableItems()
    {
        string? previous = SelectedDataItem?.Id;
        OnPropertyChanged(nameof(ReusableItems));
        var items = ReusableItems;
        SelectedDataItem = items.FirstOrDefault(i => i.Id == previous) ?? items.FirstOrDefault();
        NotifyEdited();
    }

    /// <summary>在新行键入已有名称时显示匹配的代码与类型。确认保存前可继续修改，类型不符时保留独立项。</summary>
    private void AttributeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (AllowReuse && _session.Document.UniqueDataItemCode && sender is ConceptualAttributeDraftViewModel { IsNewItem: true, IsPrimaryIdentifier: false } row
            && e.PropertyName == nameof(row.Name))
        {
            var matches = _session.Document.DataItems.Where(i => string.Equals(i.DisplayName, row.Name.Trim(), StringComparison.OrdinalIgnoreCase)
                && Attributes.All(a => a.DataItemId != i.Id)
                && !_session.Document.ConceptualEntities.Any(o => o.Attributes.Any(a => a.IsPrimaryIdentifier && a.DataItemId == i.Id))).Take(2).ToArray();
            if (matches.Length == 1 && row.SelectedType == ConceptualDataType.Resolve(matches[0].LogicalType, matches[0].RawDataType) && row.Length == "50" && row.Precision == "" && row.Scale == "")
            {
                var source = matches[0];
                row.Code = source.Code;
                row.Length = ConceptualDataType.IsMax(source.RawDataType) ? "MAX" : source.Length?.ToString() ?? "";
                row.Precision = source.Precision?.ToString() ?? "";
                row.Scale = source.Scale?.ToString() ?? "";
            }
        }
        NotifyEdited();
    }
    private void NotifyEdited() => ApplyCommand.NotifyCanExecuteChanged();
    /// <summary>当前模型的复用策略由工具菜单统一管理。</summary>
    public bool AllowReuse => _session.Document.AllowDataItemReuse;

    private bool HasChanges() => Name != _source.DisplayName || Code != _source.Code || Comment != _source.Comment || Generated != _source.Generated
        || Attributes.Any(a => a.HasChanges) || !Attributes.Select(a => (a.Id, a.DataItemId)).SequenceEqual(_source.Attributes.Select(a => (a.Id, a.DataItemId)));

    /// <summary>在当前行前插入或在末端追加属性和配套数据项，两者直到应用才进入模型。</summary>
    [RelayCommand]
    private void AddAttribute(string? position)
    {
        int number = 1;
        var used = Attributes.Select(a => a.Code).Concat(_session.Document.DataItems.Select(i => i.Code)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        while (used.Contains($"Attribute_{number}")) number++;
        string name = $"Attribute_{number}";
        var item = new DataItem { Code = name, DisplayName = name, LogicalType = LogicalDataType.NVarChar, Length = 50 };
        var row = new ConceptualAttributeDraftViewModel(new ConceptualAttribute { DataItemId = item.Id }, item, isNewItem: true);
        row.PropertyChanged += AttributeChanged;
        int index = position == "insert" && SelectedAttribute != null ? Attributes.IndexOf(SelectedAttribute) : Attributes.Count;
        Attributes.Insert(index, row);
        SelectedAttribute = row;
        NotifyEdited();
    }

    /// <summary>解除当前实体的属性绑定，数据字典及其他实体的绑定保留。</summary>
    [RelayCommand]
    private void RemoveAttribute()
    {
        if (SelectedAttribute is not { } row) return;
        int index = Attributes.IndexOf(row);
        row.PropertyChanged -= AttributeChanged;
        Attributes.RemoveAt(index);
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

    public void MoveAttributeTo(ConceptualAttributeDraftViewModel row, ConceptualAttributeDraftViewModel target)
    {
        int from = Attributes.IndexOf(row), to = Attributes.IndexOf(target);
        if (_session.IsReadOnly || from < 0 || to < 0 || from == to) return;
        Attributes.Move(from, to);
        SelectedAttribute = row;
        NotifyEdited();
    }

    /// <summary>用已有共享数据项创建属性，或修复当前行已丢失的数据项引用。</summary>
    [RelayCommand]
    private void ReuseDataItem()
    {
        if (SelectedDataItem is not { } item || Attributes.Any(a => a.DataItemId == item.Id)
            || (SelectedAttribute?.IsMissing != true && !ReusableItems.Contains(item))) return;
        ConceptualAttributeDraftViewModel row;
        if (SelectedAttribute is { IsMissing: true } previous)
        {
            previous.PropertyChanged -= AttributeChanged;
            row = previous.Rebind(item);
            Attributes[Attributes.IndexOf(previous)] = row;
        }
        else
        {
            row = new(new ConceptualAttribute { DataItemId = item.Id }, item);
            Attributes.Add(row);
        }
        row.PropertyChanged += AttributeChanged;
        SelectedAttribute = row;
        RefreshReusableItems();
    }

    /// <summary>应用草稿并保留窗口。</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))] private void Apply() => TryApply();
    /// <summary>确认成功才关闭窗口。</summary>
    [RelayCommand] private void Accept() { if (TryApply()) _close(); }
    /// <summary>取消自上次应用起尚未保存的编辑。</summary>
    [RelayCommand] private void Cancel() => _close();

    /// <summary>对实体元数据与各行进行校验，再由文档会话原子保存。</summary>
    private bool TryApply()
    {
        if (!HasChanges()) return true;
        ErrorText = "";
        if (!ReferenceEquals(_source, _session.Document.FindConceptualEntity(_source.Id)))
        {
            ErrorText = "实体已在其他操作中改变。请取消并重新打开实体属性。";
            return false;
        }
        var others = _session.Document.ConceptualEntities.Where(e => e.Id != _source.Id);
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Code)) ErrorText = "实体名称和代码不能为空。";
        else if (others.Any(e => string.Equals(e.Code, Code.Trim(), StringComparison.OrdinalIgnoreCase))) ErrorText = $"实体代码“{Code.Trim()}”重复。";
        if (HasError) { SelectedTab = 0; return false; }

        HashSet<string> codes = new(StringComparer.OrdinalIgnoreCase);
        foreach (var row in Attributes)
        {
            ErrorText = row.Validate() ?? "";
            if (!HasError && !codes.Add(row.Code.Trim())) ErrorText = $"实体中的属性代码“{row.Code.Trim()}”重复。";
            if (HasError) { SelectedAttribute = row; SelectedTab = 1; return false; }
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
            if (AllowReuse && _session.Document.UniqueDataItemCode)
            {
                var primary = others.SelectMany(e => e.Attributes).Where(a => a.IsPrimaryIdentifier)
                    .Select(a => a.DataItemId).ToHashSet();
                foreach (var row in Attributes.Where(a => a.IsNewItem && !a.IsPrimaryIdentifier))
                {
                    var item = dataItems.Single(i => i.Id == row.DataItemId);
                    var matches = _session.Document.DataItems.Where(i => !primary.Contains(i.Id)
                        && !revised.Attributes.Any(a => a.DataItemId == i.Id)
                        && string.Equals(i.DisplayName, item.DisplayName, StringComparison.OrdinalIgnoreCase)
                        && (!row.SelectedType.IsCustom || row.CustomType == i.RawDataType)
                        && row.IsMax == ConceptualDataType.IsMax(i.RawDataType)
                        && row.SelectedType == ConceptualDataType.Resolve(i.LogicalType, i.RawDataType)
                        && (i.LogicalType, i.Length, i.Precision, i.Scale) == (item.LogicalType, item.Length, item.Precision, item.Scale)).Take(2).ToList();
                    if (matches.Count != 1) continue;
                    revised.Attributes.Single(a => a.Id == row.Id).DataItemId = matches[0].Id;
                    dataItems.Remove(item);
                }
            }
            if (_session.Document.UniqueDataItemCode)
            {
                var reserved = _session.Document.DataItems.Select(i => i.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var item in dataItems.Where(i => _session.Document.FindDataItem(i.Id) == null))
                {
                    string code = item.Code;
                    for (int n = 2; !reserved.Add(item.Code); n++) item.Code = $"{code}_{n}";
                }
            }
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
}
