using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;
using Modeling.Workbench.Themes;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 工作台多主题引擎联动、画布 HUD 快捷开关与全局 <c>Ctrl+K</c> 速搜命令面板扩展。
/// </summary>
public sealed partial class WorkbenchViewModel
{
    private bool _syncingTheme;

    /// <summary>获取全部内置工作台主题语义色板（默认首选风格 C：经典精密 CAD 蓝灰风）。</summary>
    public IReadOnlyList<WorkbenchThemePalette> AvailableThemes { get; } = WorkbenchThemeCatalog.All;

    /// <summary>获取画布右上角 CAD 工程标题框文字（模型名、目标 DBMS 与当前图纸）。</summary>
    public string CanvasTitleBlockText
    {
        get
        {
            string model = string.IsNullOrWhiteSpace(DocumentDisplayName) ? "未命名模型" : DocumentDisplayName;
            string diagram = SelectedDiagramTab?.Name ?? ActiveDiagramKind.ToString();
            return CanOpenDatabaseGeneration
                ? $"Model: {model}  |  DBMS: {SelectedDialect}  |  {diagram}"
                : $"Model: {model}  |  {diagram}";
        }
    }

    /// <summary>获取当前是否处于非默认指针工具模式（用于动态显示放置/连线操作提示条）。</summary>
    public bool IsNonPointerToolActive => ActiveTool != Canvas.CanvasToolMode.Pointer;

    /// <summary>获取或设置当前激活的工作台主题语义色板。</summary>
    [ObservableProperty] private WorkbenchThemePalette _selectedTheme = WorkbenchThemeCatalog.ClassicCad;

    /// <summary>获取新建模型向导中的搜索筛选关键词（方案 2 顶部检索框）。</summary>
    [ObservableProperty] private string _newModelSearchQuery = string.Empty;

    /// <summary>获取或设置新建模型向导左侧选中的分类（全部 / 数据模型 / 流程与需求 / UML 与架构）。</summary>
    [ObservableProperty] private string _selectedNewModelCategory = "全部模型";

    /// <summary>获取新建模型向导左侧分类导航列表。</summary>
    public IReadOnlyList<string> NewModelCategories { get; } = ["全部模型", "数据模型", "流程与需求", "UML 与架构"];

    /// <summary>获取按分类与关键词实时筛选后的模型类型卡片集合。</summary>
    public IReadOnlyList<NewModelType> FilteredModelTypes
    {
        get
        {
            string q = (NewModelSearchQuery ?? string.Empty).Trim();
            return ModelTypes.Where(t =>
            {
                bool inCategory = SelectedNewModelCategory switch
                {
                    "数据模型" => t.ShortCode is "PDM" or "CDM" or "LDM" or "DMM",
                    "流程与需求" => t.ShortCode is "BPM" or "RQM" or "PRJ",
                    "UML 与架构" => t.ShortCode is "OOM" or "EAM" or "XSM",
                    _ => true
                };
                if (!inCategory) return false;
                if (string.IsNullOrEmpty(q)) return true;
                return t.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || Localization.UiText.Translate(t.DisplayTitle).Contains(q, StringComparison.OrdinalIgnoreCase)
                    || Localization.UiText.Translate(t.Description).Contains(q, StringComparison.OrdinalIgnoreCase)
                    || t.ShortCode.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || t.Description.Contains(q, StringComparison.OrdinalIgnoreCase);
            }).ToArray();
        }
    }

    partial void OnNewModelSearchQueryChanged(string value) => OnPropertyChanged(nameof(FilteredModelTypes));

    partial void OnSelectedNewModelCategoryChanged(string value) => OnPropertyChanged(nameof(FilteredModelTypes));

    /// <summary>切换新建模型对话框左侧分类标签。</summary>
    /// <param name="category">目标分类名称。</param>
    [RelayCommand]
    private void SelectNewModelCategory(string? category)
    {
        if (!string.IsNullOrWhiteSpace(category))
        {
            SelectedNewModelCategory = category;
        }
    }

    /// <summary>获取当前自由批注/标题框正文的行数与字数统计。</summary>
    public string AnnotationStatsText
    {
        get
        {
            string text = EditAnnotationText ?? string.Empty;
            int lines = string.IsNullOrEmpty(text) ? 0 : text.Replace("\r\n", "\n").Split('\n').Length;
            return $"{lines} 行 · {text.Length} 字";
        }
    }

    /// <summary>在右侧批注/标题框检查器中一键套用预设视觉样式（蓝灰标题框 / 琥珀便签 / 翡翠说明 / 极简线框）。</summary>
    /// <param name="presetKey">预设键名。</param>
    [RelayCommand]
    private void ApplyAnnotationStylePreset(string? presetKey)
    {
        switch (presetKey)
        {
            case "CadBlue":
                EditAnnotationFillColor = "#EDF4FC";
                EditAnnotationStrokeColor = "#255794";
                break;
            case "AmberNote":
                EditAnnotationFillColor = "#FFFBEB";
                EditAnnotationStrokeColor = "#D97706";
                break;
            case "EmeraldInfo":
                EditAnnotationFillColor = "#ECFDF5";
                EditAnnotationStrokeColor = "#059669";
                break;
            case "SlateWire":
                EditAnnotationFillColor = "#F8FAFC";
                EditAnnotationStrokeColor = "#64748B";
                break;
        }

        StatusMessage = "已应用批注预设配色，点击「保存」即可写入图纸。";
    }

    /// <summary>获取或设置全局 <c>Ctrl+K</c> 速搜与命令面板是否处于打开状态。</summary>
    [ObservableProperty] private bool _isQuickPaletteOpen;

    /// <summary>获取或设置全局 <c>Ctrl+K</c> 速搜面板中的实时检索关键词。</summary>
    [ObservableProperty] private string _quickPaletteQuery = string.Empty;

    /// <summary>获取或设置全局 <c>Ctrl+K</c> 速搜面板当前高亮选中的结果条目。</summary>
    [ObservableProperty] private QuickCommandPaletteItem? _selectedQuickPaletteItem;

    /// <summary>获取全局 <c>Ctrl+K</c> 速搜面板的匹配结果列表。</summary>
    public ObservableCollection<QuickCommandPaletteItem> QuickPaletteResults { get; } = [];

    /// <summary>响应主题选择变化：同步 AtomUI 暗色状态、跨文档标签页主题一致化与状态栏提示。</summary>
    /// <param name="value">新选中的主题语义色板。</param>
    partial void OnSelectedThemeChanged(WorkbenchThemePalette value)
    {
        if (value is null || _syncingTheme)
        {
            return;
        }

        _syncingTheme = true;
        try
        {
            if (IsDarkMode != value.IsDark)
            {
                IsDarkMode = value.IsDark;
            }
            else
            {
                _ = ApplyThemeSafeAsync(value.IsDark);
            }

            foreach (WorkbenchViewModel doc in Workspace.Documents)
            {
                if (!ReferenceEquals(doc, this))
                {
                    doc.ApplySyncedTheme(value);
                }
            }

            StatusMessage = $"已切换工作台主题为「{value.DisplayName}」— {value.Description}。";
        }
        finally
        {
            _syncingTheme = false;
        }
    }

    /// <summary>在兼容开关 <see cref="IsDarkMode"/> 变化时反向同步对应的亮/暗主题色板。</summary>
    /// <param name="isDark">新的暗色模式标志。</param>
    private void SyncThemeFromDarkModeFlag(bool isDark)
    {
        if (_syncingTheme || SelectedTheme.IsDark == isDark)
        {
            return;
        }

        _syncingTheme = true;
        try
        {
            WorkbenchThemePalette mapped = isDark ? WorkbenchThemeCatalog.ObsidianDark : WorkbenchThemeCatalog.ClassicCad;
            SelectedTheme = mapped;
            foreach (WorkbenchViewModel doc in Workspace.Documents)
            {
                if (!ReferenceEquals(doc, this))
                {
                    doc.ApplySyncedTheme(mapped);
                }
            }
        }
        finally
        {
            _syncingTheme = false;
        }
    }

    /// <summary>由工作区广播调用，将其他文档标签页同步到统一主题而不触发重复广播。</summary>
    /// <param name="palette">目标主题语义色板。</param>
    internal void ApplySyncedTheme(WorkbenchThemePalette palette)
    {
        if (_syncingTheme)
        {
            return;
        }

        _syncingTheme = true;
        try
        {
            SelectedTheme = palette;
            IsDarkMode = palette.IsDark;
        }
        finally
        {
            _syncingTheme = false;
        }
    }

    /// <summary>从工作区活动文档继承初始主题（新文档创建或打开时调用）。</summary>
    private void InheritWorkspaceTheme()
    {
        WorkbenchThemePalette inherited = Workspace.ActiveDocument?.SelectedTheme ?? WorkbenchThemeCatalog.ClassicCad;
        _syncingTheme = true;
        try
        {
            SelectedTheme = inherited;
            IsDarkMode = inherited.IsDark;
        }
        finally
        {
            _syncingTheme = false;
        }
    }

    /// <summary>按枚举名称切换工作台主题（供菜单项与快捷命令面板调用）。</summary>
    /// <param name="kindName">主题枚举名（ClassicCad / DaylightPro / ObsidianDark / HighContrast）。</param>
    [RelayCommand]
    private void SelectTheme(string? kindName)
    {
        if (!string.IsNullOrWhiteSpace(kindName) && Enum.TryParse(kindName, ignoreCase: true, out WorkbenchThemeKind kind))
        {
            SelectedTheme = WorkbenchThemeCatalog.Get(kind);
        }
    }

    /// <summary>切换当前图纸的 CAD 制图网格/点阵背景显示（供画布悬浮 HUD 调用）。</summary>
    [RelayCommand]
    private void ToggleGrid()
    {
        if (string.IsNullOrWhiteSpace(ActiveDiagramId))
        {
            return;
        }

        DiagramDisplayPreferences next = CanvasDisplayPreferences.Clone();
        next.ShowGrid = !next.ShowGrid;
        _session.UpdateDiagramDisplayPreferences(ActiveDiagramId, next);
        StatusMessage = next.ShowGrid ? "已显示画布制图网格。" : "已隐藏画布制图网格。";
    }

    /// <summary>点击底部状态栏诊断徽章时展开底部抽屉并直达「检查结果」页签。</summary>
    [RelayCommand]
    private void OpenCheckResultsFromStatusBar()
    {
        IsBottomDrawerVisible = true;
        if (CheckResults.Count == 0 && Diagnostics.Count > 0)
        {
            SetCheckResults(Diagnostics);
        }

        SelectedBottomTabIndex = CheckResultsTabIndex;
    }

    /// <summary>响应速搜输入框内容变化并实时刷新匹配列表。</summary>
    /// <param name="value">新的检索关键词。</param>
    partial void OnQuickPaletteQueryChanged(string value) => RebuildQuickPaletteResults();

    /// <summary>打开全局 <c>Ctrl+K</c> 速搜与快捷命令面板。</summary>
    [RelayCommand]
    private void OpenQuickPalette()
    {
        QuickPaletteQuery = string.Empty;
        RebuildQuickPaletteResults();
        IsQuickPaletteOpen = true;
    }

    /// <summary>关闭全局 <c>Ctrl+K</c> 速搜与快捷命令面板。</summary>
    [RelayCommand]
    private void CloseQuickPalette() => IsQuickPaletteOpen = false;

    /// <summary>执行速搜面板中被点击或按回车确认的结果条目。</summary>
    /// <param name="item">目标条目；为空时自动执行当前选中项。</param>
    [RelayCommand]
    private void ExecuteQuickPaletteItem(QuickCommandPaletteItem? item)
    {
        QuickCommandPaletteItem? target = item ?? SelectedQuickPaletteItem ?? QuickPaletteResults.FirstOrDefault();
        IsQuickPaletteOpen = false;
        if (target is null)
        {
            return;
        }

        switch (target.ActionKey)
        {
            case "Table":
                EnsureDiagramOfKind(DiagramKind.PhysicalEr);
                FocusTable(target.TargetId);
                IsInspectorVisible = true;
                StatusMessage = $"已定位至物理表：{target.Title}。";
                break;

            case "Column":
                if (target.TargetId.Split('|', 2) is [var tableId, var colId])
                {
                    EnsureDiagramOfKind(DiagramKind.PhysicalEr);
                    FocusTable(tableId);
                    SelectedColumnItem = SelectedTableColumns.FirstOrDefault(c => string.Equals(c.Id, colId, StringComparison.Ordinal));
                    IsInspectorVisible = true;
                    StatusMessage = $"已定位至列：{target.Title}。";
                }
                break;

            case "Symbol":
                LocateBrowserSymbol(target.TargetId);
                StatusMessage = $"已定位至模型对象：{target.Title}。";
                break;

            case "Diagram":
                SwitchToDiagram(target.TargetId);
                StatusMessage = $"已切换至图纸：{target.Title}。";
                break;

            case "Theme":
                Workspace.ShowAppearanceCommand.Execute(null);
                break;

            case "Command":
                ExecuteQuickPaletteCommandAction(target.TargetId);
                break;
        }
    }

    /// <summary>按关键词重建全局速搜面板的候选结果列表（涵盖表、列、图纸、多模型对象、主题与核心命令）。</summary>
    private void RebuildQuickPaletteResults()
    {
        string q = (QuickPaletteQuery ?? string.Empty).Trim();
        bool Matches(params string?[] fields)
        {
            if (string.IsNullOrEmpty(q))
            {
                return true;
            }

            foreach (string? field in fields)
            {
                if (!string.IsNullOrEmpty(field) && field.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        List<QuickCommandPaletteItem> items = [];

        // 1. 物理表与核心列
        foreach (Table table in _session.Document.Tables)
        {
            if (Matches(table.DisplayName, table.Code, table.Schema, table.Comment))
            {
                items.Add(new QuickCommandPaletteItem(
                    $"{table.DisplayName} ({table.Code})",
                    $"物理表 · {table.Columns.Count} 列 · 架构 {table.Schema}",
                    "物理表",
                    "#2B579A",
                    "Table",
                    table.Id));
            }

            if (!string.IsNullOrEmpty(q))
            {
                HashSet<string> pkColIds = table.Keys
                    .Where(k => k.IsPrimary)
                    .SelectMany(k => k.ColumnIds)
                    .ToHashSet(StringComparer.Ordinal);

                foreach (Column col in table.Columns)
                {
                    if (Matches(col.DisplayName, col.Code, col.LogicalType.ToString()))
                    {
                        bool isPk = pkColIds.Contains(col.Id);
                        items.Add(new QuickCommandPaletteItem(
                            $"{table.Code}.{col.Code}",
                            $"{col.DisplayName} · {col.LogicalType}{(isPk ? " [PK]" : string.Empty)}",
                            "字段列",
                            "#0E7490",
                            "Column",
                            $"{table.Id}|{col.Id}"));
                    }
                }
            }
        }

        // 2. 图纸切换
        foreach (Diagram diagram in _session.Document.Diagrams)
        {
            if (Matches(diagram.Name, diagram.Kind.ToString()))
            {
                items.Add(new QuickCommandPaletteItem(
                    diagram.Name,
                    $"模型图纸 · {diagram.Kind}",
                    "图纸",
                    "#1D4ED8",
                    "Diagram",
                    diagram.Id));
            }
        }

        // 3. 视图、CDM、LDM、BPM、OOM 对象
        foreach (DatabaseView view in _session.Document.Views)
        {
            if (Matches(view.DisplayName, view.Code))
            {
                items.Add(new QuickCommandPaletteItem($"{view.DisplayName} ({view.Code})", "PDM 数据库视图", "视图", "#0891B2", "Symbol", view.Id));
            }
        }

        foreach (ConceptualEntity entity in _session.Document.ConceptualEntities)
        {
            if (Matches(entity.DisplayName, entity.Code))
            {
                items.Add(new QuickCommandPaletteItem($"{entity.DisplayName} ({entity.Code})", "CDM 概念实体", "CDM", "#0F766E", "Symbol", entity.Id));
            }
        }

        foreach (LogicalEntity entity in _session.Document.LogicalEntities)
        {
            if (Matches(entity.DisplayName, entity.Code))
            {
                items.Add(new QuickCommandPaletteItem($"{entity.DisplayName} ({entity.Code})", "LDM 逻辑实体", "LDM", "#047857", "Symbol", entity.Id));
            }
        }

        foreach (BpmNode node in _session.Document.BpmNodes)
        {
            if (Matches(node.Name, node.Code))
            {
                items.Add(new QuickCommandPaletteItem($"{node.Name} ({node.Code})", $"BPM 节点 · {node.Kind}", "BPM", "#B45309", "Symbol", node.Id));
            }
        }

        foreach (OomClassifier cls in _session.Document.OomClassifiers)
        {
            if (Matches(cls.DisplayName, cls.Name, cls.Namespace))
            {
                items.Add(new QuickCommandPaletteItem($"{cls.DisplayName} ({cls.Name})", $"OOM UML · {cls.Kind} · {cls.Namespace}", "OOM", "#6D28D9", "Symbol", cls.Id));
            }
        }

        // 主题相关搜索统一打开外观设置，防止绕过确认与偏好保存。
        if (Matches("外观", "设置", "主题", "语言", "theme", "language", "言語", Localization.UiText.Get("AppearanceSettings"), Localization.UiText.Get("ChooseAppearance")) ||
            AvailableThemes.Any(theme => Matches(theme.DisplayName, theme.Description, theme.Kind.ToString(), Localization.UiText.Translate(theme.DisplayName))))
            items.Add(new QuickCommandPaletteItem(Localization.UiText.Get("AppearanceSettings"), Localization.UiText.Get("ChooseAppearance"), Localization.UiText.Get("Settings"), "#475569", "Theme", ""));

        // 5. 高频工程命令
        if (Workspace.SupportsSaveAll && Workspace.HasDocuments &&
            Matches("全部保存", "SaveAll", "Ctrl+Alt+S", Localization.UiText.Get("SaveAll"), Localization.UiText.Get("SaveAllHint")))
            items.Add(new QuickCommandPaletteItem(Localization.UiText.Get("SaveAll") + " (Ctrl+Alt+S)",
                Localization.UiText.Get("SaveAllHint"), Localization.UiText.Get("CommandType"), "#334155", "Command", "SaveAll"));

        (string Title, string Sub, string Key)[] commands =
        [
            ("生成物理数据模型 (PDM · Ctrl+Shift+P)", "从 CDM/LDM 一步生成独立 PDM 模型与表继承", "GeneratePdm"),
            ("生成逻辑数据模型 (LDM · Ctrl+Shift+L)", "从 CDM 生成规范化逻辑数据模型", "GenerateLdm"),
            ("生成面向对象模型 (OOM · Ctrl+Shift+O)", "从 PDM/LDM/CDM 生成 UML 类图模型", "GenerateOom"),
            ("新建工作区目录 (New Folder)", "在 Object Browser 中创建多级模型分组目录", "NewFolder"),
            ("检查模型 (F4)", "运行全模型规则检查并定位违规对象", "CheckModel"),
            ("生成数据库 DDL (Ctrl+G)", "打开数据库脚本生成与预览对话框", "GenerateDdl"),
            ("自动布局当前图纸", "按拓扑依赖自动排布全部实体与关系", "AutoLayout"),
            ("全图适配窗口 (F8)", "缩放并居中显示当前图纸全部图元", "FitAll"),
            ("恢复 100% 实际比例 (F5)", "将画布缩放置回 100%", "ActualSize"),
            ("切换制图网格显示", "开启或隐藏画布 CAD 工程网格线", "ToggleGrid"),
            ("切换打印分页线 (F10)", "开启或隐藏多页打印虚线分页边界", "TogglePageBreaks"),
            ("切换鹰眼缩略图", "开启或隐藏右下角画布导航鹰眼", "ToggleMinimap"),
            ("打开脚本与逆向控制台", "进入自动化脚本与源码逆向面板", "RunScript"),
            ("导出 Word (.docx) 设计说明书", "生成标准 OpenXML 工程数据字典文档", "ExportWord"),
            ("保存工作空间 (.sws)", "持久化当前多文档工作区清单", "SaveWorkspace"),
            ("撤销上一步操作 (Ctrl+Z)", "回滚最近一次模型修改命令", "Undo"),
            ("重做操作 (Ctrl+Y)", "恢复已撤销的模型修改命令", "Redo")
        ];

        foreach (var cmd in commands)
        {
            string title = Localization.UiText.Translate(cmd.Title);
            string hint = Localization.UiText.Translate(cmd.Sub);
            if (Matches(cmd.Title, cmd.Sub, cmd.Key, title, hint))
            {
                items.Add(new QuickCommandPaletteItem(title, hint, Localization.UiText.Get("CommandType"), "#334155", "Command", cmd.Key));
            }
        }

        SyncCollection(QuickPaletteResults, items.Take(40));
        SelectedQuickPaletteItem = QuickPaletteResults.FirstOrDefault();
    }

    /// <summary>分发执行速搜面板中的内置工作台命令键。</summary>
    /// <param name="commandKey">命令键。</param>
    private void ExecuteQuickPaletteCommandAction(string commandKey)
    {
        switch (commandKey)
        {
            case "GeneratePdm":
                OpenGeneratePdmDialogCommand.Execute(null);
                break;
            case "GenerateLdm":
                OpenGenerateLdmDialog();
                break;
            case "GenerateOom":
                OpenGenerateOomDialog();
                break;
            case "NewFolder":
                CreateWorkspaceFolder(SelectedBrowserTreeNode);
                break;
            case "CheckModel":
                OpenCheckModel();
                break;
            case "GenerateDdl":
                ExportDdlFile();
                break;
            case "AutoLayout":
                AutoLayoutActiveDiagram();
                break;
            case "FitAll":
                FitAllCanvas();
                break;
            case "ActualSize":
                ActualSizeCanvas();
                break;
            case "ToggleGrid":
                ToggleGrid();
                break;
            case "TogglePageBreaks":
                TogglePageBreaks();
                break;
            case "ToggleMinimap":
                ToggleMinimap();
                break;
            case "RunScript":
                IsBottomDrawerVisible = true;
                SelectedBottomTabIndex = 10;
                break;
            case "ExportWord":
                _ = ExportWordDocxReportAsync();
                break;
            case "SaveWorkspace":
                _ = SaveWorkspaceSwsAsync();
                break;
            case "SaveAll":
                if (Workspace.SaveAllCommand.CanExecute(null)) Workspace.SaveAllCommand.Execute(null);
                break;
            case "Undo":
                Undo();
                break;
            case "Redo":
                Redo();
                break;
        }
    }
}
