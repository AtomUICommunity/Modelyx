using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Validation;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    private const int CheckResultsTabIndex = 8;
    private string? _checkDocumentId;
    private PersistedCheckSettings? _loadedCheckSettings;
    private Dictionary<string, CheckRuleViewModel> _confirmedRules = [];
    private HashSet<string> _excludedCheckObjects = [];
    private List<DiagnosticItemViewModel> _lastCheck = [];

    /// <summary>获取或设置检查参数窗口是否开启，供共享桌面及浏览器视图控制输入范围。</summary>
    [ObservableProperty] private bool _isCheckModelOpen;

    /// <summary>获取或设置当前参数页（选项或选择）。</summary>
    [ObservableProperty] private int _checkParameterTab;

    /// <summary>获取参数页中当前选中的规则。工具栏的级别设置只作用于该项。</summary>
    [ObservableProperty] private CheckRuleViewModel? _selectedCheckRule;

    /// <summary>获取可启停或更改报告级别的检查规则。</summary>
    public ObservableCollection<CheckRuleViewModel> CheckRules { get; } = [];

    /// <summary>获取当前文档供用户勾选检查的对象。</summary>
    public ObservableCollection<CheckObjectViewModel> CheckObjects { get; } = [];

    /// <summary>获取上次手工检查中符合显示过滤条件的结果。</summary>
    public ObservableCollection<DiagnosticItemViewModel> CheckResults { get; } = [];

    /// <summary>获取或设置结果过滤器。索引依次对应全部、错误、警告、提示。</summary>
    [ObservableProperty] private int _checkResultFilter;

    /// <summary>获取或设置结果列表中供定位和更正的当前问题。</summary>
    [ObservableProperty] private DiagnosticItemViewModel? _selectedCheckResult;

    /// <summary>右侧表检查器中的页签号。诊断跳转时将其切换到列、键与索引或外键。</summary>
    [ObservableProperty] private int _tableInspectorTab;

    /// <summary>获取或设置键列表中当前选中的行。</summary>
    [ObservableProperty] private KeyItemViewModel? _selectedInspectorKey;

    /// <summary>获取或设置索引列表中当前选中的行。</summary>
    [ObservableProperty] private IndexItemViewModel? _selectedInspectorIndex;

    /// <summary>获取或设置外键列表中当前选中的行。</summary>
    [ObservableProperty] private ForeignKeyItemViewModel? _selectedInspectorReference;

    /// <summary>获取包含未过滤计数的最近一次检查统计，即使结果为空仍可确认检查已执行。</summary>
    public string CheckResultSummary => _checkCounts is { } counts
        ? Localization.UiText.Format("DiagnosticCounts", counts.Errors, counts.Warnings, counts.Total)
        : Localization.UiText.Get("NoChecksYet");

    private (int Errors, int Warnings, int Total)? _checkCounts;

    /// <summary>按上次确定的参数重新创建草稿。另一个窗口占用工作台时不处理全局 F4。</summary>
    [RelayCommand]
    private void OpenCheckModel()
    {
        if (!Workspace.HasDocuments || !CanOpenObjectProperties) return;
        ResetCheckForNewModel();
        CheckRules.Clear();
        foreach (var rule in CheckModelCatalog.Rules())
            CheckRules.Add(_confirmedRules.TryGetValue(rule.Code, out var saved) ? saved.Copy() : rule);
        CheckObjects.Clear();
        foreach (var item in CheckModelCatalog.Objects(CurrentDocument))
        {
            item.IsSelected = !_excludedCheckObjects.Contains(item.Id);
            CheckObjects.Add(item);
        }
        SelectedCheckRule = CheckRules.FirstOrDefault();
        CheckParameterTab = 0;
        IsCheckModelOpen = true;
    }

    /// <summary>取消参数编辑。上次确认的规则、对象选择和结果均不受影响。</summary>
    [RelayCommand]
    private void CancelCheckModel() => IsCheckModelOpen = false;

    /// <summary>更改规则列表当前行的报告级别，重新打开参数时恢复上次确定的设置。</summary>
    [RelayCommand]
    private void SetCheckRuleSeverity(string level)
    {
        if (SelectedCheckRule is { } rule)
            rule.SeverityIndex = level switch { "error" => 1, "warning" => 2, _ => 0 };
    }

    /// <summary>批量选中或取消当前页的规则/对象，参数取 all 或 none。</summary>
    [RelayCommand]
    private void SelectCheckItems(string mode)
    {
        bool selected = mode == "all";
        if (CheckParameterTab == 0)
        {
            foreach (var rule in CheckRules) rule.IsEnabled = selected;
        }
        else
        {
            foreach (var item in CheckObjects) item.IsSelected = selected;
        }
    }

    /// <summary>把当前画布的选择转换为模型对象，选中表时检查其包含的列、键和索引。</summary>
    [RelayCommand]
    private void UseCheckGraphicalSelection()
    {
        var diagram = CurrentDocument.Diagrams.FirstOrDefault(d => d.Id == ActiveDiagramId);
        if (diagram is null) return;
        HashSet<string> symbols = new(_multiSelectedSymbolIds, StringComparer.Ordinal);
        if (SelectedSymbolId is not null) symbols.Add(SelectedSymbolId);
        HashSet<string> targets = diagram.TableSymbols.Where(s => symbols.Contains(s.Id)).Select(s => s.TableId)
            .Concat(diagram.NodeSymbols.Where(s => symbols.Contains(s.Id)).Select(s => s.ModelObjectId)).ToHashSet(StringComparer.Ordinal);
        if (SelectedForeignKeyId is not null) targets.Add(SelectedForeignKeyId);
        foreach (var item in CheckObjects)
            item.IsSelected = targets.Contains(item.Id) || (item.TableId is not null && targets.Contains(item.TableId));
    }

    /// <summary>提交检查参数并持久化保存到模型文档的 CheckSettings，在最新文档快照上执行校验。</summary>
    [RelayCommand]
    private void ConfirmCheckModel()
    {
        if (!IsCheckModelOpen) return;
        _confirmedRules = CheckRules.ToDictionary(r => r.Code, r => r.Copy(), StringComparer.Ordinal);
        _excludedCheckObjects = CheckObjects.Where(o => !o.IsSelected).Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        PersistCheckSettingsToDocument();
        IsCheckModelOpen = false;
        CheckAgain();
    }

    /// <summary>仅在检查规则实际变化时生成一条可撤销的编辑。保留未识别的规则及不属于 F4 窗口的生成选项。</summary>
    private void PersistCheckSettingsToDocument()
    {
        // 原生 XML 没有 Modelyx 的检查参数字段。此时与只读评审一样，仅使用本页签确认的规则。
        if (IsCheckReadOnly || _saveInNativeFormat) return;

        var settings = CurrentDocument.CheckSettings?.Clone() ?? new PersistedCheckSettings();
        bool changed = false;
        foreach (var rule in _confirmedRules.Values)
        {
            // 旧版文件可能保存了所有默认值，按实际行为比较，单纯运行检查不改变模型。
            var previous = settings.RuleOverrides.LastOrDefault(item => item.RuleCode == rule.Code);
            int severity = previous?.Severity switch { "Error" => 1, "Warning" => 2, _ => 0 };
            if (rule.IsEnabled == (previous?.IsEnabled ?? true) && rule.SeverityIndex == severity &&
                rule.AutoCorrect == (rule.SupportsAutoCorrection && previous?.AutoCorrect == true)) continue;

            changed = true;
            settings.RuleOverrides.RemoveAll(item => item.RuleCode == rule.Code);
            if (rule.IsEnabled && rule.SeverityIndex == 0 && !rule.AutoCorrect) continue;
            settings.RuleOverrides.Add(new PersistedCheckRuleOverride
            {
                RuleCode = rule.Code,
                IsEnabled = rule.IsEnabled,
                Severity = rule.SeverityIndex switch { 1 => "Error", 2 => "Warning", _ => "Default" },
                AutoCorrect = rule.AutoCorrect
            });
        }
        if (changed) _session.ExecuteEdit("修改模型检查规则", doc => doc.CheckSettings = settings);
    }

    /// <summary>从当前文档已持久化的 <see cref="PersistedCheckSettings"/> 恢复 F4 检查规则参数。</summary>
    private void RestorePersistedCheckSettings()
    {
        _confirmedRules.Clear();
        _loadedCheckSettings = CurrentDocument.CheckSettings;
        if (_loadedCheckSettings is not { } settings) return;
        Dictionary<string, CheckRuleViewModel> catalog = CheckModelCatalog.Rules().ToDictionary(r => r.Code, StringComparer.Ordinal);
        foreach (PersistedCheckRuleOverride item in settings.RuleOverrides)
        {
            if (!catalog.TryGetValue(item.RuleCode, out CheckRuleViewModel? rule)) continue;
            rule.IsEnabled = item.IsEnabled;
            rule.SeverityIndex = item.Severity switch { "Error" => 1, "Warning" => 2, _ => 0 };
            if (rule.SupportsAutoCorrection) rule.AutoCorrect = item.AutoCorrect;
            _confirmedRules[rule.Code] = rule.Copy();
        }
    }

    /// <summary>沿用已确认的规则级别和对象选择，在最新文档上重新检查；已修复问题随结果一起更新。</summary>
    [RelayCommand]
    private void CheckAgain() => RunCheck(true);

    /// <summary>执行校验并刷新结果。单项更正后的刷新跳过批量自动更正，以便改动严格限于所选问题。</summary>
    private void RunCheck(bool allowAutoCorrection, IReadOnlySet<string>? scope = null, Func<ModelDocument>? scopedSource = null)
    {
        ResetCheckForNewModel();
        var validated = _validator.Validate(scopedSource?.Invoke() ?? CurrentDocument);
        bool Included(ModelDiagnostic d) => !_excludedCheckObjects.Contains(d.TargetObjectId ?? CurrentDocument.Id)
            && (scope == null || scope.Contains(d.TargetObjectId ?? CurrentDocument.Id));
        var automatic = validated.Where(d => allowAutoCorrection && Included(d)
            && _confirmedRules.TryGetValue(d.Code, out var rule) && rule.IsEnabled && rule.AutoCorrect && rule.SupportsAutoCorrection).ToList();
        int corrected = CorrectProblems(automatic);
        if (corrected > 0) validated = _validator.Validate(scopedSource?.Invoke() ?? CurrentDocument);
        List<DiagnosticItemViewModel> results = [];
        foreach (ModelDiagnostic item in validated)
        {
            _confirmedRules.TryGetValue(item.Code, out var rule);
            if (rule?.IsEnabled == false || !Included(item)) continue;
            DiagnosticSeverity severity = rule?.SeverityIndex switch
            {
                1 => DiagnosticSeverity.Error,
                2 => DiagnosticSeverity.Warning,
                _ => item.Severity
            };
            results.Add(DiagnosticItemViewModel.From(item, severity));
        }
        SetCheckResults(results);
        StatusMessage = Localization.UiText.Format("ModelChecked", CheckResultSummary);
        if (corrected > 0) StatusMessage += " · " + Localization.UiText.Format("AutoCorrected", corrected);
        if (automatic.Count > 0 && corrected == 0 && IsCheckReadOnly) StatusMessage += " · " + Localization.UiText.Get("CheckReadOnly");
    }

    /// <summary>把手动检查或实际数据库生成的可定位问题发布到同一结果窗口。</summary>
    private void SetCheckResults(IEnumerable<DiagnosticItemViewModel> results)
    {
        _lastCheck = results.OrderByDescending(r => r.Severity).ThenBy(r => r.Code, StringComparer.Ordinal).ToList();
        _checkCounts = (_lastCheck.Count(r => r.Severity == DiagnosticSeverity.Error),
            _lastCheck.Count(r => r.Severity == DiagnosticSeverity.Warning), _lastCheck.Count);
        OnPropertyChanged(nameof(CheckResultSummary));
        RefreshCheckFilter();
        IsBottomDrawerVisible = true;
        SelectedBottomTabIndex = CheckResultsTabIndex;
    }

    /// <summary>表示当前角色是否只允许检查，不可把更正提交到文档。</summary>
    private bool IsCheckReadOnly => _session.IsReadOnly;

    /// <summary>把同次检查中的更正合并为一次撤销。只读模型不会被改动。</summary>
    private int CorrectProblems(List<ModelDiagnostic> problems)
    {
        if (problems.Count == 0 || IsCheckReadOnly) return 0;
        int count = 0;
        _session.ExecuteEdit("自动更正模型检查问题", doc => count = ModelCheckCorrection.Apply(doc, problems));
        return count;
    }

    /// <summary>手动自动更正只处理选中的问题，修复前先在当前模型中重新确认问题仍然存在。</summary>
    [RelayCommand]
    private void AutoCorrectCheckResult()
    {
        if (SelectedCheckResult is not { SupportsAutoCorrection: true } selected) return;
        if (!TryBeginModelEdit("自动更正模型")) return;
        var fresh = _validator.Validate(CurrentDocument).Where(d => d.Code == selected.Code && d.TargetObjectId == selected.TargetObjectId).ToList();
        CorrectProblems(fresh);
        RunCheck(false);
    }

    /// <summary>文档身份改变时清除上一份模型的选项及结果，并从新文档还原持久化的 F4 检查参数。</summary>
    private void ResetCheckForNewModel()
    {
        if (_checkDocumentId == CurrentDocument.Id)
        {
            // 撤销、重做及自动化编辑会更换同一模型的快照。只同步规则，不重置当前对象选择。
            if (!ReferenceEquals(_loadedCheckSettings, CurrentDocument.CheckSettings))
                RestorePersistedCheckSettings();
            return;
        }
        _checkDocumentId = CurrentDocument.Id;
        _excludedCheckObjects.Clear();
        _lastCheck.Clear();
        CheckResults.Clear();
        SelectedCheckResult = null;
        CheckResultFilter = 0;
        _checkCounts = null;
        OnPropertyChanged(nameof(CheckResultSummary));
        IsCheckModelOpen = false;
        RestorePersistedCheckSettings();
    }

    /// <summary>改变结果显示级别时即时更新清单，不重新运行校验器。</summary>
    partial void OnCheckResultFilterChanged(int value) => RefreshCheckFilter();

    /// <summary>保留可见的问题选择。原问题已修复或被隐藏时改选首项。</summary>
    private void RefreshCheckFilter()
    {
        var previous = SelectedCheckResult;
        DiagnosticSeverity? severity = CheckResultFilter switch
        {
            1 => DiagnosticSeverity.Error, 2 => DiagnosticSeverity.Warning, 3 => DiagnosticSeverity.Info, _ => null
        };
        CheckResults.Clear();
        foreach (var item in _lastCheck.Where(r => severity is null || r.Severity == severity)) CheckResults.Add(item);
        SelectedCheckResult = CheckResults.FirstOrDefault(r => previous is not null && r.Code == previous.Code && r.TargetObjectId == previous.TargetObjectId && r.Location == previous.Location)
            ?? CheckResults.FirstOrDefault();
    }

    /// <summary>在当前过滤后的问题列表中选中首项、前项、后项或末项，到达边界时保持选择。</summary>
    [RelayCommand]
    private void NavigateCheckResult(string direction)
    {
        if (CheckResults.Count == 0) return;
        int current = SelectedCheckResult is null ? 0 : CheckResults.IndexOf(SelectedCheckResult);
        int next = direction switch { "first" => 0, "last" => CheckResults.Count - 1, "previous" => current - 1, _ => current + 1 };
        SelectedCheckResult = CheckResults[Math.Clamp(next, 0, CheckResults.Count - 1)];
    }

    /// <summary>按稳定标识打开错误对象，表和列直接进入属性页，其余支持的对象在图纸或检查器中定位。</summary>
    [RelayCommand]
    private void CorrectCheckResult()
    {
        if (SelectedCheckResult is not { } problem) return;
        if (problem.TargetObjectId is { } id && FindDiagnosticTable(id) is { } table)
        {
            SelectDiagnosticDiagram(table.Id);
            OpenTableProperties(table.Id, id);
            if (id == table.Id && problem.Code is "MDL010" or "MDL011" && TableProperties is { } sheet) sheet.SelectedTab = 2;
            return;
        }
        if (problem.TargetObjectId is { } target)
        {
            var doc = CurrentDocument;
            if (ExtendedObjectPropertiesViewModel.HasModelRelation(doc, target))
            {
                SelectDiagnosticDiagram(target);
                OpenModelProperties("ModelRelation", target);
                return;
            }
            var conceptual = doc.ConceptualEntities.FirstOrDefault(e => e.Id == target || e.Attributes.Any(a => a.Id == target || a.DataItemId == target));
            if (conceptual != null) { LocateBrowserSymbol(conceptual.Id); OpenModelProperties("CdmEntity", conceptual.Id, target == conceptual.Id ? null : target); return; }
            var logical = doc.LogicalEntities.FirstOrDefault(e => e.Id == target || e.Attributes.Any(a => a.Id == target) || e.Identifiers.Any(i => i.Id == target));
            if (logical != null) { LocateBrowserSymbol(logical.Id); OpenModelProperties("LogicalEntity", logical.Id, target == logical.Id ? null : target); return; }
            var classifier = doc.OomClassifiers.FirstOrDefault(c => c.Id == target || c.Attributes.Any(a => a.Id == target) || c.Operations.Any(o => o.Id == target));
            if (classifier != null) { LocateBrowserSymbol(classifier.Id); OpenModelProperties("OomClassifier", classifier.Id, target == classifier.Id ? null : target); return; }
            if (OpenModelProperties("BpmNode", target) || OpenModelProperties("BpmParticipant", target))
            {
                SelectDiagnosticDiagram(target);
                return;
            }
        }
        JumpToDiagnosticTarget(problem);
    }

    /// <summary>找出表或表内列、键及索引所属的表，为无图符的子对象提供属性入口。</summary>
    private Table? FindDiagnosticTable(string id) => CurrentDocument.FindTable(id) ?? CurrentDocument.Tables.FirstOrDefault(
        t => t.FindColumn(id) is not null || t.Keys.Any(k => k.Id == id) || t.Indexes.Any(i => i.Id == id));

    /// <summary>优先显示含目标对象的现有图。当引用未放在图上时仍可通过其所属表定位。</summary>
    private void SelectDiagnosticDiagram(string id)
    {
        bool Contains(Diagram d) => d.TableSymbols.Any(s => s.TableId == id) || d.NodeSymbols.Any(s => s.ModelObjectId == id)
            || d.ForeignKeySymbols.Any(s => s.ForeignKeyId == id) || d.EdgeSymbols.Any(s => s.ModelRelationId == id);
        if (CurrentDocument.Diagrams.FirstOrDefault(d => d.Id == ActiveDiagramId) is { } active && Contains(active)) return;
        if (CurrentDocument.Diagrams.FirstOrDefault(Contains) is { } found) SwitchToDiagram(found.Id);
    }
}
