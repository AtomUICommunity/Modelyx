using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Sessions;
using Modeling.Application.Validation;
using Modeling.Database.Dialects;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>物理表属性表单。常规和列页签共享同一份草稿，每次应用只产生一步撤销。</summary>
public sealed partial class TablePropertiesViewModel : ObservableObject
{
    private readonly DocumentSession _session;
    private readonly Action _close;
    private readonly Func<SqlServerScriptOptions>? _previewFormat;
    private readonly Func<string, string, Task<bool>>? _savePreview;
    private readonly Func<bool>? _enforceUniqueCodes;
    private readonly DdlGeneratorRegistry _ddlRegistry = new(new ModelValidator());
    private Table _source;
    private List<DatabaseTrigger> _sourceTriggers = [];
    private bool _syncingPrimary;

    /// <summary>加载指定物理表，按需要从检查结果定位到列页签。</summary>
    /// <param name="session">当前文档会话。</param>
    /// <param name="table">目标物理表快照。</param>
    /// <param name="columnId">可选的初始列稳定标识。</param>
    /// <param name="close">确认或取消时关闭当前属性窗口。</param>
    /// <param name="previewFormat">读取工作区共享的单表格式。</param>
    /// <param name="savePreview">通过宿主保存当前预览，取消时返回 false。</param>
    /// <param name="enforceUniqueCodes">读取工作区全局代码唯一开关。</param>
    public TablePropertiesViewModel(DocumentSession session, Table table, string? columnId, Action close,
        Func<SqlServerScriptOptions>? previewFormat = null, Func<string, string, Task<bool>>? savePreview = null,
        Func<bool>? enforceUniqueCodes = null)
    {
        _session = session;
        _source = table;
        _close = close;
        _previewFormat = previewFormat;
        _savePreview = savePreview;
        _enforceUniqueCodes = enforceUniqueCodes;
        _name = table.DisplayName;
        _code = table.Code;
        _owner = table.Schema;
        _comment = table.Comment;
        _packageName = table.PackageName ?? string.Empty;
        _tablespace = table.Tablespace ?? string.Empty;
        _partitionClause = table.PartitionClause ?? string.Empty;
        _linkNameAndCode = table.Code == table.DisplayName;
        Keys = new(false, Columns, SyncPrimaryMarkers, CanRemoveKey);
        Indexes = new(true, Columns, () => ApplyCommand.NotifyCanExecuteChanged(), _ => true);
        LoadColumns(columnId);
        Keys.Load(table, null);
        Indexes.Load(table, null);
        LoadExtendedCollections(null, null);
        SyncPrimaryMarkers();
        SelectedTab = columnId is null ? 0 : 1;
        RefreshSqlPreview();
    }

    /// <summary>显示当前对象名称和代码。</summary>
    public string Title => Localization.UiText.Format("PropertiesOf", Localization.UiText.Translate("表"), $"{_source.DisplayName} ({_source.Code})");

    /// <summary>与表内顺序一致的可编辑列。</summary>
    public ObservableCollection<TablePropertyColumnViewModel> Columns { get; } = [];

    /// <summary>本次表属性事务中的主键和候选键列表。</summary>
    public TableConstraintListViewModel Keys { get; }
    /// <summary>本次表属性事务中的有序物理索引列表。</summary>
    public TableConstraintListViewModel Indexes { get; }
    /// <summary>附着于本表的触发器草稿列表（对应页签 4“触发器”）。</summary>
    public ObservableCollection<TablePropertyTriggerViewModel> Triggers { get; } = [];
    /// <summary>本表的表级 CHECK 约束草稿列表（对应页签 5“物理选项”）。</summary>
    public ObservableCollection<TablePropertyCheckViewModel> CheckConstraints { get; } = [];

    /// <summary>检查结果或浏览器进入时按稳定标识定位具体子对象。</summary>
    public void SelectObject(string? objectId)
    {
        if (objectId is null) return;
        if (Keys.Items.FirstOrDefault(k => k.Id == objectId) is { } key) { SelectedTab = 2; Keys.Selected = key; }
        else if (Indexes.Items.FirstOrDefault(i => i.Id == objectId) is { } index) { SelectedTab = 3; Indexes.Selected = index; }
        else if (Triggers.FirstOrDefault(t => t.Id == objectId) is { } trigger) { SelectedTab = 4; SelectedTrigger = trigger; }
    }

    /// <summary>防止删除已有外键引用的目标键，提示具体的依赖约束。</summary>
    private bool CanRemoveKey(string keyId)
    {
        var referencing = _session.Document.ForeignKeys.FirstOrDefault(f => f.ParentTableId == _source.Id && f.TargetKeyId == keyId);
        if (referencing is null) return true;
        ErrorText = $"此键被外键“{referencing.ConstraintName}”引用。请先修改或删除该外键。";
        return false;
    }

    /// <summary>用户正在编辑的业务名称。</summary>
    [ObservableProperty] private string _name;
    /// <summary>用户正在编辑的数据库标识符。</summary>
    [ObservableProperty] private string _code;
    /// <summary>拥有此表的数据库架构，可为空。</summary>
    [ObservableProperty] private string _owner;
    /// <summary>业务注释，支持换行。</summary>
    [ObservableProperty] private string _comment;
    /// <summary>在本次属性编辑中根据业务名称同步代码。</summary>
    [ObservableProperty] private bool _linkNameAndCode;
    /// <summary>当前页签（0=常规、1=列、2=键、3=索引、4=触发器、5=物理选项、6=SQL预览）。</summary>
    [ObservableProperty] private int _selectedTab;
    /// <summary>表所属模型包路径（对应页签 5“物理选项”）。</summary>
    [ObservableProperty] private string _packageName = string.Empty;
    /// <summary>物理表空间名称（对应页签 5“物理选项”）。</summary>
    [ObservableProperty] private string _tablespace = string.Empty;
    /// <summary>表分区子句（对应页签 5“物理选项”）。</summary>
    [ObservableProperty] private string _partitionClause = string.Empty;
    /// <summary>当前在触发器页签中选中的触发器草稿。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedTrigger)), NotifyPropertyChangedFor(nameof(SelectedTriggerBodySql))]
    private TablePropertyTriggerViewModel? _selectedTrigger;
    /// <summary>指示是否已选中触发器。</summary>
    public bool HasSelectedTrigger => SelectedTrigger is not null;
    /// <summary>安全代理当前选中触发器的 SQL 正文，避免无选中项时的空引用绑定。</summary>
    public string SelectedTriggerBodySql
    {
        get => SelectedTrigger?.BodySql ?? string.Empty;
        set
        {
            if (SelectedTrigger is not null && SelectedTrigger.BodySql != value)
            {
                SelectedTrigger.BodySql = value;
                OnPropertyChanged();
            }
        }
    }
    /// <summary>当前在物理选项页签中选中的检查约束草稿。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedCheckConstraint))] private TablePropertyCheckViewModel? _selectedCheckConstraint;
    /// <summary>指示是否已选中表级检查约束。</summary>
    public bool HasSelectedCheckConstraint => SelectedCheckConstraint is not null;
    /// <summary>单表实时 DDL SQL 预览文本（对应页签 6“SQL 预览”）。</summary>
    [ObservableProperty] private string _sqlPreview = string.Empty;
    /// <summary>列列表内的当前行。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelectedColumn))] private TablePropertyColumnViewModel? _selectedColumn;
    /// <summary>当前是否可以从列页建立关联的键或索引。</summary>
    public bool HasSelectedColumn => SelectedColumn is not null;
    /// <summary>校验或写入失败时显示的可恢复错误。</summary>
    [ObservableProperty] private string _errorText = string.Empty;
    /// <summary>是否显示错误消息。</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    /// <summary>同步模式下跟随业务名称编辑代码。</summary>
    partial void OnNameChanged(string value)
    {
        if (LinkNameAndCode) Code = value;
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>开启同步后立即匹配当前名称。</summary>
    partial void OnLinkNameAndCodeChanged(bool value)
    {
        if (value) Code = Name;
    }

    /// <summary>更新错误信息可见性。</summary>
    partial void OnErrorTextChanged(string value) => OnPropertyChanged(nameof(HasError));
    /// <summary>代码变更后更新应用按钮。</summary>
    partial void OnCodeChanged(string value) => ApplyCommand.NotifyCanExecuteChanged();
    /// <summary>所有者变更后更新应用按钮。</summary>
    partial void OnOwnerChanged(string value) => ApplyCommand.NotifyCanExecuteChanged();
    /// <summary>注释变更后更新应用按钮。</summary>
    partial void OnCommentChanged(string value) => ApplyCommand.NotifyCanExecuteChanged();
    /// <summary>模型包路径变更后更新应用按钮。</summary>
    partial void OnPackageNameChanged(string value) => ApplyCommand.NotifyCanExecuteChanged();
    /// <summary>物理表空间变更后更新应用按钮。</summary>
    partial void OnTablespaceChanged(string value) => ApplyCommand.NotifyCanExecuteChanged();
    /// <summary>分区子句变更后更新应用按钮。</summary>
    partial void OnPartitionClauseChanged(string value) => ApplyCommand.NotifyCanExecuteChanged();
    /// <summary>切换到 SQL 预览页签时即时基于当前表单草稿刷新 DDL 预览。</summary>
    partial void OnSelectedTabChanged(int value)
    {
        if (value == 6) RefreshSqlPreview();
    }

    /// <summary>检测元数据、列、键、索引、物理选项或触发器是否有待提交更改。</summary>
    private bool HasChanges() => _bindings.Count != 0 || Name != _source.DisplayName || Code != _source.Code
        || Owner != _source.Schema || Comment != _source.Comment
        || (PackageName ?? string.Empty).Trim() != (_source.PackageName ?? string.Empty).Trim()
        || (Tablespace ?? string.Empty).Trim() != (_source.Tablespace ?? string.Empty).Trim()
        || (PartitionClause ?? string.Empty).Trim() != (_source.PartitionClause ?? string.Empty).Trim()
        || Columns.Any(c => c.HasChanges)
        || !Columns.Select(c => c.Id).SequenceEqual(_source.Columns.Select(c => c.Id))
        || Keys.Items.Any(k => k.HasChanges) || !Keys.Items.Select(k => k.Id).SequenceEqual(_source.Keys.Select(k => k.Id))
        || Indexes.Items.Any(i => i.HasChanges) || !Indexes.Items.Select(i => i.Id).SequenceEqual(_source.Indexes.Select(i => i.Id))
        || CheckConstraints.Any(ck => ck.HasChanges) || !CheckConstraints.Select(ck => ck.Id).SequenceEqual(_source.CheckConstraints.Select(ck => ck.Id))
        || Triggers.Any(tr => tr.HasChanges) || !Triggers.Select(tr => tr.Id).SequenceEqual(_sourceTriggers.Select(tr => tr.Id));

    /// <summary>从当前文档加载本表附着的触发器与表级检查约束草稿集合。</summary>
    /// <param name="selectedTriggerId">需保持选中的触发器标识。</param>
    /// <param name="selectedCheckId">需保持选中的检查约束标识。</param>
    private void LoadExtendedCollections(string? selectedTriggerId, string? selectedCheckId)
    {
        foreach (var old in Triggers) old.PropertyChanged -= ExtendedItemChanged;
        Triggers.Clear();
        _sourceTriggers = _session.Document.Triggers
            .Where(t => string.Equals(t.TableId, _source.Id, StringComparison.Ordinal))
            .Select(t => t.Clone())
            .ToList();
        foreach (DatabaseTrigger tr in _sourceTriggers)
        {
            TablePropertyTriggerViewModel vm = new(tr);
            vm.PropertyChanged += ExtendedItemChanged;
            Triggers.Add(vm);
        }
        SelectedTrigger = Triggers.FirstOrDefault(t => t.Id == selectedTriggerId) ?? Triggers.FirstOrDefault();

        foreach (var old in CheckConstraints) old.PropertyChanged -= ExtendedItemChanged;
        CheckConstraints.Clear();
        foreach (CheckConstraint ck in _source.CheckConstraints)
        {
            TablePropertyCheckViewModel vm = new(ck);
            vm.PropertyChanged += ExtendedItemChanged;
            CheckConstraints.Add(vm);
        }
        SelectedCheckConstraint = CheckConstraints.FirstOrDefault(c => c.Id == selectedCheckId) ?? CheckConstraints.FirstOrDefault();
    }

    /// <summary>触发器或检查约束草稿属性改变时刷新应用按钮状态。</summary>
    private void ExtendedItemChanged(object? sender, PropertyChangedEventArgs e) => ApplyCommand.NotifyCanExecuteChanged();

    /// <summary>在触发器页签新增一条默认触发器草稿。</summary>
    [RelayCommand]
    private void AddTrigger()
    {
        int seq = Triggers.Count + 1;
        string trigName = $"TRG_{Code}_Audit_{seq}";
        TablePropertyTriggerViewModel vm = new(new DatabaseTrigger
        {
            TableId = _source.Id,
            Name = trigName,
            Timing = "AFTER",
            Event = "INSERT, UPDATE",
            BodySql = "-- 填写触发器业务 SQL\nSELECT 1;"
        });
        vm.PropertyChanged += ExtendedItemChanged;
        Triggers.Add(vm);
        SelectedTrigger = vm;
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>删除当前选中的触发器草稿。</summary>
    [RelayCommand]
    private void RemoveTrigger()
    {
        if (SelectedTrigger is not { } trig) return;
        int idx = Triggers.IndexOf(trig);
        trig.PropertyChanged -= ExtendedItemChanged;
        Triggers.RemoveAt(idx);
        SelectedTrigger = Triggers.Count == 0 ? null : Triggers[Math.Min(idx, Triggers.Count - 1)];
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>在物理选项页签新增一条表级 CHECK 检查约束草稿。</summary>
    [RelayCommand]
    private void AddCheckConstraint()
    {
        int seq = CheckConstraints.Count + 1;
        string defaultCol = Columns.FirstOrDefault()?.Code ?? "Id";
        TablePropertyCheckViewModel vm = new(new CheckConstraint
        {
            Name = $"CK_{Code}_{seq}",
            Expression = $"{defaultCol} IS NOT NULL"
        });
        vm.PropertyChanged += ExtendedItemChanged;
        CheckConstraints.Add(vm);
        SelectedCheckConstraint = vm;
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>删除当前选中的表级 CHECK 检查约束草稿。</summary>
    [RelayCommand]
    private void RemoveCheckConstraint()
    {
        if (SelectedCheckConstraint is not { } ck) return;
        int idx = CheckConstraints.IndexOf(ck);
        ck.PropertyChanged -= ExtendedItemChanged;
        CheckConstraints.RemoveAt(idx);
        SelectedCheckConstraint = CheckConstraints.Count == 0 ? null : CheckConstraints[Math.Min(idx, CheckConstraints.Count - 1)];
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>使用当前表属性表单的实时草稿构建单表临时模型并生成目标方言 DDL 预览。</summary>
    [RelayCommand]
    private void RefreshSqlPreview()
    {
        Table previewTable = new()
        {
            Id = _source.Id,
            DisplayName = string.IsNullOrWhiteSpace(Name) ? _source.DisplayName : Name.Trim(),
            Code = string.IsNullOrWhiteSpace(Code) ? _source.Code : Code.Trim(),
            Schema = Owner?.Trim() ?? string.Empty,
            Comment = Comment ?? string.Empty,
            PackageName = string.IsNullOrWhiteSpace(PackageName) ? null : PackageName.Trim(),
            Tablespace = string.IsNullOrWhiteSpace(Tablespace) ? null : Tablespace.Trim(),
            PartitionClause = string.IsNullOrWhiteSpace(PartitionClause) ? null : PartitionClause.Trim(),
            Columns = Columns.Select(c => c.ToColumn()).ToList(),
            Keys = Keys.Items.Select(k => k.ToKey()).ToList(),
            Indexes = Indexes.Items.Select(i => i.ToIndex()).ToList(),
            CheckConstraints = CheckConstraints.Select(ck => ck.ToCheckConstraint()).ToList()
        };
        ModelDocument previewDoc = new()
        {
            DisplayName = previewTable.DisplayName,
            TargetDialect = _session.Document.TargetDialect,
            TargetDialectVersion = _session.Document.TargetDialectVersion,
            Schemas = string.IsNullOrWhiteSpace(previewTable.Schema) ? [] : [previewTable.Schema],
            DbmsProfiles = _session.Document.DbmsProfiles.Select(p => p.Clone()).ToList(),
            Tables = [previewTable],
            Triggers = Triggers.Select(t => t.ToTrigger(previewTable.Id)).ToList()
        };
        var format = _previewFormat?.Invoke() ?? new SqlServerScriptOptions();
        format.FilterSnapshot(previewDoc);
        var result = _ddlRegistry.GenerateScript(previewDoc, format);
        ExportMessage = string.Empty;
        _hasScript = !string.IsNullOrWhiteSpace(result.FullScript);
        SqlPreview = string.IsNullOrWhiteSpace(result.FullScript)
            ? string.Join(Environment.NewLine, result.Diagnostics.Select(d => d.Message)) : result.FullScript;
    }

    [ObservableProperty] private string _exportMessage = string.Empty;
    private bool _hasScript;

    [RelayCommand]
    private async Task ExportSqlPreviewAsync()
    {
        if (!_hasScript || _savePreview is null || string.IsNullOrWhiteSpace(SqlPreview))
        {
            ExportMessage = "没有可导出的 SQL 脚本。";
            return;
        }
        string code = string.IsNullOrWhiteSpace(Code) ? _source.Code : Code;
        if (string.IsNullOrWhiteSpace(code)) code = Name;
        string stem = new string(code.Select(c => char.IsControl(c) || "<>:\"/\\|?*".Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        if (stem.Length == 0) stem = "table";
        if (System.Text.RegularExpressions.Regex.IsMatch(stem, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase)) stem = "_" + stem;
        try
        {
            ExportMessage = await _savePreview(stem + ".sql", SqlPreview) ? "已导出 SQL。" : "已取消导出。";
        }
        catch (OperationCanceledException) { ExportMessage = "已取消导出。"; }
        catch (Exception) { ExportMessage = "导出失败，请检查保存位置和写入权限。"; }
    }

    public void MoveColumn(TablePropertyColumnViewModel row, TablePropertyColumnViewModel target)
    {
        int from = Columns.IndexOf(row), to = Columns.IndexOf(target);
        if (from < 0 || to < 0 || from == to || _session.IsReadOnly) return;
        Columns.Move(from, to);
        Keys.RefreshChoices();
        Indexes.RefreshChoices();
        SelectedColumn = row;
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>应用后以新快照为基线重载草稿，保留当前行。</summary>
    /// <param name="columnId">需要保持选中的列标识。</param>
    private void LoadColumns(string? columnId)
    {
        foreach (var old in Columns) old.PropertyChanged -= ColumnChanged;
        Columns.Clear();
        foreach (var column in _source.Columns)
        {
            TablePropertyColumnViewModel row = new(column, _session.Document.TargetDialect);
            row.PropertyChanged += ColumnChanged;
            Columns.Add(row);
        }
        SelectedColumn = Columns.FirstOrDefault(c => c.Id == columnId) ?? Columns.FirstOrDefault();
    }

    /// <summary>列单元格改变时更新应用按钮。</summary>
    private void ColumnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is TablePropertyColumnViewModel edited && e.PropertyName is nameof(edited.Name) or nameof(edited.Code) or nameof(edited.PhysicalType) or nameof(edited.DefaultType))
        {
            _bindings.Remove(edited.Id);
            if (edited == SelectedColumn) RefreshCandidates();
        }
        if (!_syncingPrimary && e.PropertyName == nameof(TablePropertyColumnViewModel.IsPrimary)
            && sender is TablePropertyColumnViewModel column)
        {
            Keys.SetPrimaryMember(column, column.IsPrimary, Code);
            SyncPrimaryMarkers();
        }
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>显示主键页中定义的实际列，包括被引用键不允许删除时的勾选还原。</summary>
    private void SyncPrimaryMarkers()
    {
        _syncingPrimary = true;
        try
        {
            var ids = Keys.Items.Where(k => k.IsMarked).SelectMany(k => k.Members).Select(m => m.ColumnId).ToHashSet(StringComparer.Ordinal);
            foreach (var column in Columns) column.IsPrimary = ids.Contains(column.Id);
        }
        finally { _syncingPrimary = false; }
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>从列页直接创建候选键或索引，并切入相应页继续追加复合列。</summary>
    [RelayCommand]
    private void CreateConstraintForColumn(string kind)
    {
        if (SelectedColumn is not { } column) return;
        var editor = kind == "index" ? Indexes : Keys;
        editor.AddCommand.Execute(null);
        editor.AvailableColumn = column;
        editor.AddMemberCommand.Execute(null);
        SelectedTab = editor.IsIndex ? 3 : 2;
    }

    /// <summary>插入或追加一行，并生成表内尚未使用的默认名。</summary>
    /// <param name="position">Insert 表示选中行之前，其余情况追加。</param>
    [RelayCommand]
    private void AddColumn(string? position)
    {
        int suffix = 1;
        string name;
        do { name = $"Column_{suffix++}"; }
        while (Columns.Any(c => string.Equals(c.Code, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)));
        var row = new TablePropertyColumnViewModel(new Column { Code = name, DisplayName = name, LogicalType = LogicalDataType.Integer }, _session.Document.TargetDialect);
        row.PropertyChanged += ColumnChanged;
        int index = position == "Insert" && SelectedColumn is not null ? Columns.IndexOf(SelectedColumn) : Columns.Count;
        Columns.Insert(index, row);
        SelectedColumn = row;
        Keys.RefreshChoices();
        Indexes.RefreshChoices();
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>移除当前行，提交时由会话清理键、索引和外键中对此列的引用。</summary>
    [RelayCommand]
    private void RemoveColumn()
    {
        if (SelectedColumn is not { } row) return;
        int index = Columns.IndexOf(row);
        row.PropertyChanged -= ColumnChanged;
        _bindings.Remove(row.Id);
        Columns.RemoveAt(index);
        Keys.RemoveColumn(row.Id);
        Indexes.RemoveColumn(row.Id);
        SelectedColumn = Columns.Count == 0 ? null : Columns[Math.Min(index, Columns.Count - 1)];
        ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>提交草稿后保留窗口，供继续编辑。</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Apply() => TryApply();

    /// <summary>提交成功才关闭，校验失败保留输入供修正。</summary>
    [RelayCommand]
    private void Accept()
    {
        if (TryApply()) _close();
    }

    /// <summary>关闭并丢弃上次应用后的输入。</summary>
    [RelayCommand]
    private void Cancel() => _close();

    /// <summary>核对字段和对象唯一性，并在授权会话内创建一个原子变更。</summary>
    private bool TryApply()
    {
        if (!HasChanges()) return true;
        ErrorText = string.Empty;
        if (!ReferenceEquals(_source, _session.Document.FindTable(_source.Id)))
        {
            ErrorText = "表已在其他操作中改变。请取消并重新打开表属性。";
            return false;
        }
        string name = Name?.Trim() ?? "", code = Code?.Trim() ?? "", owner = Owner?.Trim() ?? "";
        var others = _session.Document.Tables.Where(t => t.Id != _source.Id);
        if (name.Length == 0 || code.Length == 0)
            ErrorText = name.Length == 0 ? "表名称不能为空。" : "表代码不能为空。";
        else if (others.Any(t => string.Equals(t.Schema, owner, StringComparison.OrdinalIgnoreCase)
            && string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase)))
            ErrorText = $"该所有者下已存在代码为“{code}”的表。请修改代码或所有者。";
        else if (others.Any(t => string.Equals(t.PackageName ?? "", _source.PackageName ?? "", StringComparison.OrdinalIgnoreCase)
            && string.Equals(t.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
            ErrorText = $"同一包中已存在名称为“{name}”的表。";
        else if (_enforceUniqueCodes?.Invoke() == true
            && !string.Equals(code, _source.Code, StringComparison.OrdinalIgnoreCase)
            && FindExternalTableCodeConflict(code) is { } externalTableOwner)
            ErrorText = $"表代码“{code}”已在模型“{externalTableOwner}”中存在。当前已开启全局代码唯一，请修改代码或在「设置」中关闭全局代码唯一。";
        if (HasError) { SelectedTab = 0; return false; }
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase), codes = new(StringComparer.OrdinalIgnoreCase);
        bool enforceUnique = _enforceUniqueCodes?.Invoke() == true;
        var originalCodes = _source.Columns.ToDictionary(c => c.Id, c => c.Code, StringComparer.Ordinal);
        foreach (var row in Columns)
        {
            if (string.IsNullOrWhiteSpace(row.Name) || string.IsNullOrWhiteSpace(row.Code))
                ErrorText = "列的名称和代码不能为空。";
            else if (!names.Add(row.Name.Trim())) ErrorText = $"表内的列名称“{row.Name}”重复。";
            else if (!codes.Add(row.Code.Trim())) ErrorText = $"表内的列代码“{row.Code}”重复。";
            else if (enforceUnique && !_bindings.ContainsKey(row.Id)
                && (!originalCodes.TryGetValue(row.Id, out var oldCode) || !string.Equals(oldCode, row.Code.Trim(), StringComparison.OrdinalIgnoreCase))
                && FindReusableColumnCodeConflict(row.Code.Trim()) is { } columnConflict)
                ErrorText = $"列代码“{row.Code.Trim()}”已在「{columnConflict}」中存在。当前已开启全局代码唯一，请通过下方「复用定义」引入，或在「设置」中关闭全局代码唯一。";
            if (HasError) { SelectedTab = 1; SelectedColumn = row; return false; }
        }
        if (Keys.Validate() is { } keyError) { SelectedTab = 2; ErrorText = keyError; return false; }
        if (Indexes.Validate() is { } indexError) { SelectedTab = 3; ErrorText = indexError; return false; }
        try
        {
            string? selectedId = SelectedColumn?.Id;
            string? keyId = Keys.Selected?.Id, indexId = Indexes.Selected?.Id;
            string? triggerId = SelectedTrigger?.Id, checkId = SelectedCheckConstraint?.Id;
            _session.UpdateTableProperties(
                _source.Id,
                name,
                code,
                owner,
                Comment ?? "",
                Columns.Select(c => c.ToColumn()).ToList(),
                Keys.Items.Select(k => k.ToKey()).ToList(),
                Indexes.Items.Select(i => i.ToIndex()).ToList(),
                PackageName,
                Tablespace,
                PartitionClause,
                CheckConstraints.Select(ck => ck.ToCheckConstraint()).ToList(),
                Triggers.Select(t => t.ToTrigger(_source.Id)).ToList(),
                applyExtendedOptions: true, domainBindings: _bindings);
            _bindings.Clear();
            _source = _session.Document.FindTable(_source.Id)!;
            Name = _source.DisplayName;
            Code = _source.Code;
            Owner = _source.Schema;
            PackageName = _source.PackageName ?? string.Empty;
            Tablespace = _source.Tablespace ?? string.Empty;
            PartitionClause = _source.PartitionClause ?? string.Empty;
            LoadColumns(selectedId);
            Keys.Load(_source, keyId);
            Indexes.Load(_source, indexId);
            LoadExtendedCollections(triggerId, checkId);
            SyncPrimaryMarkers();
            RefreshSqlPreview();
            OnPropertyChanged(nameof(Title));
            ApplyCommand.NotifyCanExecuteChanged();
            return true;
        }
        catch (InvalidOperationException ex)
        {
            ErrorText = ex.Message;
            return false;
        }
    }
}
