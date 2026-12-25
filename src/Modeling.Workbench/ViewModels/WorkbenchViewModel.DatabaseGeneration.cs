using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;
using Modeling.Database.Dialects;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    private SqlServerScriptOptions _savedSqlFormat = new();
    [ObservableProperty] private SqlServerScriptOptions _sqlFormat = new();
    public bool IsSqlServerGeneration => SelectedDialect == DatabaseDialectKind.SqlServer;

    private bool _confirmedGenerationCheck = true;
    private string? _generationDocumentId;
    private DatabaseDialectKind? _generationFileDialect;
    private string? _confirmedGenerationFile;
    private HashSet<string> _excludedGenerationObjects = [];
    /// <summary>控制数据库生成窗口及工作台的模态输入范围。</summary>
    [ObservableProperty] private bool _isDatabaseGenerationOpen;
    /// <summary>显示或修改生成前的模型检查选项；新文档默认启用。</summary>
    [ObservableProperty] private bool _checkBeforeGeneration = true;
    /// <summary>脚本文件名，由保存选择器决定具体位置。</summary>
    [ObservableProperty] private string _generationFileName = string.Empty;
    /// <summary>指示当前生成参数页，进入预览时按最新选择重算脚本。</summary>
    [ObservableProperty] private int _generationTab;
    /// <summary>所选数据库对象的只读脚本预览。</summary>
    [ObservableProperty] private string _generationPreview = string.Empty;
    /// <summary>显示输入错误、宿主写入失败及取消保存的状态。</summary>
    [ObservableProperty] private string _generationMessage = string.Empty;
    /// <summary>保存选择器开启时锁定参数，避免重入写出和意外取消。</summary>
    [ObservableProperty] private bool _isGeneratingDatabase;
    /// <summary>生成时包含的表、引用、视图、索引、序列、触发器和过程。</summary>
    public ObservableCollection<CheckObjectViewModel> GenerationObjects { get; } = [];

    /// <summary>只有物理模型可以从数据库菜单或预览工具栏导出建库脚本。</summary>
    public bool CanOpenDatabaseGeneration => Workspace.HasDocuments && (CurrentDocument.Kind == ModelKind.Physical || IsPdmDiagram && CurrentDocument.Diagrams.Any(d => d.Kind == Modeling.Domain.Diagrams.DiagramKind.PhysicalEr));

    /// <summary>数据库菜单、Ctrl+G 和导出 SQL 打开同一个参数窗口。</summary>
    [RelayCommand]
    private void ExportDdlFile()
    {
        if (!CanOpenDatabaseGeneration || IsDatabaseGenerationOpen || IsObjectPropertiesOpen || IsTablePropertiesOpen ||
            IsCheckModelOpen || IsFileDialogOpen || PrintPreview.IsOpen) return;
        GenerationObjects.Clear();
        SqlFormat = _savedSqlFormat.Copy();
        OnPropertyChanged(nameof(IsSqlServerGeneration));
        var doc = CurrentDocument;
        if (_generationDocumentId != doc.Id)
        {
            _generationDocumentId = doc.Id;
            _confirmedGenerationFile = null;
            _confirmedGenerationCheck = true;
            _excludedGenerationObjects.Clear();
        }
        foreach (var t in doc.Tables)
        {
            GenerationObjects.Add(new(t.Id, $"表 · {t.GetQualifiedCode()}"));
            foreach (var i in t.Indexes) GenerationObjects.Add(new(i.Id, $"索引 · {t.GetQualifiedCode()}.{i.Name}", t.Id));
        }
        foreach (var x in doc.ForeignKeys) GenerationObjects.Add(new(x.Id, $"引用 · {x.ConstraintName}"));
        foreach (var x in doc.Sequences) GenerationObjects.Add(new(x.Id, $"序列 · {x.Name}"));
        foreach (var x in doc.Views) GenerationObjects.Add(new(x.Id, $"视图 · {x.GetQualifiedCode()}"));
        foreach (var x in doc.Triggers) GenerationObjects.Add(new(x.Id, $"触发器 · {x.Name}", x.TableId));
        foreach (var x in doc.StoredProcedures) GenerationObjects.Add(new(x.Id, $"存储过程 · {x.Name}"));
        foreach (var item in GenerationObjects) item.IsSelected = !_excludedGenerationObjects.Contains(item.Id);
        CheckBeforeGeneration = _confirmedGenerationCheck;
        if (_generationFileDialect != SelectedDialect)
        {
            _generationFileDialect = SelectedDialect;
            _confirmedGenerationFile = null;
        }
        GenerationFileName = _confirmedGenerationFile ?? $"{SanitizeFileName(doc.DisplayName)}_{SelectedDialect}.sql";
        GenerationMessage = string.Empty;
        GenerationPreview = string.Empty;
        GenerationTab = 0;
        IsDatabaseGenerationOpen = true;
    }

    /// <summary>全选或清除当前生成对象；模型自身的 F4 对象检查选择不受影响。</summary>
    [RelayCommand] private void SelectGenerationObjects(string mode)
    {
        foreach (var item in GenerationObjects) item.IsSelected = mode == "all";
    }

    /// <summary>关闭生成参数。尚未确认的生成不会写入文件或执行自动更正。</summary>
    [RelayCommand] private void CancelDatabaseGeneration()
    {
        if (!IsGeneratingDatabase) IsDatabaseGenerationOpen = false;
    }

    /// <summary>构建不修改当前模型的生成快照；取消表时同步移除依赖该表的索引、触发器和引用。</summary>
    private ModelDocument CreateGenerationSource()
    {
        var selected = CurrentDocument.Clone();
        var excluded = GenerationObjects.Where(o => !o.IsSelected).Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
        selected.Tables.RemoveAll(t => excluded.Contains(t.Id));
        foreach (var table in selected.Tables) table.Indexes.RemoveAll(i => excluded.Contains(i.Id));
        selected.Triggers.RemoveAll(t => excluded.Contains(t.Id) || excluded.Contains(t.TableId));
        selected.ForeignKeys.RemoveAll(f => excluded.Contains(f.Id) || excluded.Contains(f.ParentTableId) || excluded.Contains(f.ChildTableId));
        selected.Views.RemoveAll(v => excluded.Contains(v.Id));
        selected.Sequences.RemoveAll(s => excluded.Contains(s.Id));
        selected.StoredProcedures.RemoveAll(p => excluded.Contains(p.Id));
        if (excluded.Count != 0)
        {
            var schemas = selected.Tables.Select(t => t.Schema).Concat(selected.Sequences.Select(s => s.Schema))
                .Concat(selected.Views.Select(v => v.Schema)).Concat(selected.StoredProcedures.Select(p => p.Schema))
                .Where(s => !string.IsNullOrWhiteSpace(s)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            selected.Schemas = schemas.ToList();
        }
        SqlFormat.FilterSnapshot(selected);
        return selected;
    }

    /// <summary>建立实际生成所涉及的模型、表及其子对象标识，供 F4 规则和自动更正共同限定处理范围。</summary>
    private static HashSet<string> GenerationCheckScope(ModelDocument source)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal) { source.Id };
        foreach (var table in source.Tables)
        {
            ids.Add(table.Id);
            ids.UnionWith(table.Columns.Select(c => c.Id));
            ids.UnionWith(table.Keys.Select(k => k.Id));
            ids.UnionWith(table.Indexes.Select(i => i.Id));
        }
        ids.UnionWith(source.ForeignKeys.Select(f => f.Id));
        ids.UnionWith(source.Triggers.Select(t => t.Id));
        ids.UnionWith(source.Sequences.Select(s => s.Id));
        ids.UnionWith(source.Views.Select(v => v.Id));
        ids.UnionWith(source.StoredProcedures.Select(p => p.Id));
        return ids;
    }

    /// <summary>只读预览不触发模型自动更正或宿主保存选择器。</summary>
    partial void OnGenerationTabChanged(int value)
    {
        if (value != 4 || !IsDatabaseGenerationOpen) return;
        var plan = _ddlRegistry.GenerateScript(CreateGenerationSource(), SqlFormat);
        GenerationPreview = plan.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error)
            ? string.Join(Environment.NewLine, plan.Diagnostics.Select(d => $"{d.Code}  {d.Message}")) : plan.FullScript;
    }

    /// <summary>按已确认的模型检查配置和当前选区生成。当检查或 SQL 生成失败时显示可定位的原因，用户修复后可重试。</summary>
    [RelayCommand]
    private async Task GenerateDatabaseAsync()
    {
        if (!IsDatabaseGenerationOpen || IsGeneratingDatabase) return;
        string name = GenerationFileName.Trim();
        if (name.Length == 0 || name is "." or ".." || name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
            name.Any(char.IsControl))
        {
            GenerationMessage = "请输入有效的脚本文件名。";
            GenerationTab = 0;
            return;
        }
        if (!name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)) name += ".sql";
        var source = CreateGenerationSource();
        var scope = GenerationCheckScope(source);
        if (scope.Count <= 1)
        {
            GenerationMessage = "请选择至少一个要生成的数据库对象。";
            GenerationTab = 3;
            return;
        }
        IsGeneratingDatabase = true;
        try
        {
            _confirmedGenerationFile = name;
            _confirmedGenerationCheck = CheckBeforeGeneration;
            _excludedGenerationObjects = GenerationObjects.Where(o => !o.IsSelected).Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
            List<DiagnosticItemViewModel> diagnostics = [];
            if (CheckBeforeGeneration)
            {
                RunCheck(true, scope, CreateGenerationSource);
                diagnostics.AddRange(_lastCheck);
                if (StopOnGenerationErrors(diagnostics)) return;
                source = CreateGenerationSource();
            }
            var plan = _ddlRegistry.GenerateScript(source, SqlFormat);
            diagnostics.AddRange(plan.Diagnostics.Select(d => DiagnosticItemViewModel.From(d, d.Severity)));
            SetCheckResults(diagnostics);
            if (StopOnGenerationErrors(diagnostics)) return;
            var saved = await _platformService.SaveTextFileAsync("生成数据库脚本", name, "sql", plan.FullScript);
            if (saved is null)
            {
                GenerationMessage = "已取消保存脚本。";
                return;
            }
            _savedSqlFormat = SqlFormat.Copy();
            IsDatabaseGenerationOpen = false;
            StatusMessage = Localization.UiText.Format("ScriptCreated", saved.Value.FileName, CheckResultSummary);
        }
        catch (Exception ex)
        {
            GenerationMessage = Localization.UiText.Format("ScriptFailed", ex.Message);
            StatusMessage = "数据库脚本生成失败。";
        }
        finally { IsGeneratingDatabase = false; }
    }

    /// <summary>操作被错误阻止时关闭参数窗口并显示全部问题，避免上次的筛选隐藏错误原因。</summary>
    private bool StopOnGenerationErrors(IEnumerable<DiagnosticItemViewModel> diagnostics)
    {
        if (!diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error)) return false;
        CheckResultFilter = 0;
        SelectedCheckResult = CheckResults.FirstOrDefault(r => r.Severity == DiagnosticSeverity.Error);
        IsDatabaseGenerationOpen = false;
        StatusMessage = Localization.UiText.Format("DbStopped", CheckResultSummary);
        return true;
    }
}
