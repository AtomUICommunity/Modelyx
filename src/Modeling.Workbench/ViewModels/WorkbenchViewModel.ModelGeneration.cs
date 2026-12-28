using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Transform;
using Modeling.Application.Sessions;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 原生风格跨模型正向生成向导（<c>Ctrl+Shift+P</c> 生成 PDM、<c>Ctrl+Shift+L</c> 生成 LDM、<c>Ctrl+Shift+O</c> 生成 OOM），
/// 支持一键 CDM → PDM 直转、独立新模型生成（保留 Target Models 溯源）与三种继承物理化策略选择。
/// </summary>
public sealed partial class WorkbenchViewModel
{
    /// <summary>获取或设置跨模型生成向导对话框是否打开。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsModelGenerationOrRenameOpen))] private bool _isModelGenerationOpen;

    /// <summary>获取跨模型生成向导或重命名浮层是否任意打开。</summary>
    public bool IsModelGenerationOrRenameOpen => IsModelGenerationOpen || IsRenameDialogOpen || IsAuditFieldLibraryOpen;

    /// <summary>获取或设置目标生成模型种类标识（PDM / LDM / OOM）。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsGeneratingPdm)), NotifyPropertyChangedFor(nameof(UpdatingPdm)), NotifyPropertyChangedFor(nameof(GenerationAction))] private string _modelGenerationTargetKind = "PDM";

    /// <summary>获取或设置生成向导标题。</summary>
    [ObservableProperty] private string _modelGenerationTitle = "生成物理数据模型 (PDM)";

    /// <summary>获取或设置生成的目标模型名称。</summary>
    [ObservableProperty] private string _modelGenerationName = string.Empty;

    /// <summary>获取或设置生成 PDM 时的目标数据库方言。</summary>
    [ObservableProperty] private DatabaseDialectKind _modelGenerationDialect = DatabaseDialectKind.SqlServer;

    /// <summary>获取或设置是否生成为独立新模型标签页（true = 默认行为；false = 在当前模型内同步）。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UpdatingPdm)), NotifyPropertyChangedFor(nameof(GenerationAction))] private bool _generateAsNewModelDocument = true;

    /// <summary>获取或设置生成 PDM 时的继承物理化策略索引（0=按各继承自身配置，1=父子分表，2=仅生成子表，3=仅生成父表）。</summary>
    [ObservableProperty] private int _modelGenerationInheritanceModeIndex;

    /// <summary>获取或设置生成后是否自动对新图纸执行拓扑布局。</summary>
    [ObservableProperty] private bool _modelGenerationAutoLayout = true;

    /// <summary>获取或设置生成向导校验错误信息。</summary>
    [ObservableProperty] private string _modelGenerationError = string.Empty;

    /// <summary>当前是否正在生成物理数据模型（PDM），用于控制 DBMS 与继承策略区域显隐。</summary>
    public bool IsGeneratingPdm => string.Equals(ModelGenerationTargetKind, "PDM", StringComparison.OrdinalIgnoreCase);

    /// <summary>获取生成 PDM 向导中的继承物理化策略下拉选项。</summary>
    public IReadOnlyList<string> InheritanceStrategyOptions { get; } =
    [
        "遵循各继承自身属性配置（默认）",
        "统一：父子分表（父表 + 子表外键）",
        "统一：仅生成子表（父属性下推至各子表）",
        "统一：仅生成父表（单表合并 + DISCRIMINATOR 列）"
    ];

    /// <summary>打开 「生成物理数据模型 (PDM)」向导（<c>Ctrl+Shift+P</c>），支持 CDM/LDM 一步直转 PDM。</summary>
    /// <param name="targetNode">可选右键点击的对象浏览器模型节点；若指向非活动模型则先切换再打开向导。</param>
    [RelayCommand]
    private async Task OpenGeneratePdmDialogAsync(BrowserTreeNodeViewModel? targetNode = null)
    {
        if (targetNode?.Category == "Model")
        {
            WorkbenchViewModel targetVm = ResolveTargetModelVm(targetNode);
            if (!ReferenceEquals(targetVm, this))
            {
                Workspace.ActiveDocument = targetVm;
                await targetVm.OpenGeneratePdmDialogCommand.ExecuteAsync(null);
                return;
            }
        }

        ModelGenerationTargetKind = "PDM";
        ModelGenerationTitle = "生成物理数据模型 (Generate PDM · Ctrl+Shift+P)";
        ModelGenerationName = Workspace.GenerateUniqueModelName($"{CurrentDocument.DisplayName}_PDM");
        ModelGenerationDialect = SelectedDialect;
        ModelGenerationInheritanceModeIndex = 0;
        GenerateAsNewModelDocument = true;
        ModelGenerationAutoLayout = true;
        ModelGenerationError = string.Empty;
        ConfigurePdmTargets();
        IsModelGenerationOpen = true;
        await LoadGenerationAuditFieldsAsync();
    }

    /// <summary>打开 「生成逻辑数据模型 (LDM)」向导（<c>Ctrl+Shift+L</c>）。</summary>
    [RelayCommand]
    private void OpenGenerateLdmDialog()
    {
        ModelGenerationTargetKind = "LDM";
        ModelGenerationTitle = "生成逻辑数据模型 (Generate LDM · Ctrl+Shift+L)";
        ModelGenerationName = Workspace.GenerateUniqueModelName($"{CurrentDocument.DisplayName}_LDM");
        GenerateAsNewModelDocument = true;
        ModelGenerationAutoLayout = true;
        ModelGenerationError = string.Empty;
        IsModelGenerationOpen = true;
    }

    /// <summary>打开 「生成面向对象模型 (OOM)」向导（<c>Ctrl+Shift+O</c>）。</summary>
    [RelayCommand]
    private void OpenGenerateOomDialog()
    {
        ModelGenerationTargetKind = "OOM";
        ModelGenerationTitle = "生成面向对象模型 (Generate OOM · Ctrl+Shift+O)";
        ModelGenerationName = Workspace.GenerateUniqueModelName($"{CurrentDocument.DisplayName}_OOM");
        GenerateAsNewModelDocument = true;
        ModelGenerationAutoLayout = true;
        ModelGenerationError = string.Empty;
        IsModelGenerationOpen = true;
    }

    /// <summary>取消并关闭跨模型生成向导。</summary>
    [RelayCommand]
    private void CancelModelGeneration() => IsModelGenerationOpen = false;

    /// <summary>按 Esc 统一关闭跨模型生成向导或 F2 重命名弹窗。</summary>
    [RelayCommand]
    private void CancelModelGenerationOrRename()
    {
        if (IsAuditFieldLibraryOpen) { CancelAuditFieldLibrary(); return; }
        IsModelGenerationOpen = false;
        CancelRenameDialog();
    }

    /// <summary>执行跨模型正向生成（支持 CDM 一步直转 PDM、三种继承策略以及生成独立新模型标签页或当前文档内同步）。</summary>
    [RelayCommand]
    private async Task ConfirmModelGenerationAsync()
    {
        string targetName = (ModelGenerationName ?? string.Empty).Trim();
        if (GenerateAsNewModelDocument && !UpdatingPdm && string.IsNullOrWhiteSpace(targetName))
        {
            ModelGenerationError = "请填写目标模型名称。";
            return;
        }

        InheritanceGenerationMode? overrideInh = ModelGenerationInheritanceModeIndex switch
        {
            1 => InheritanceGenerationMode.GenerateParentAndChildren,
            2 => InheritanceGenerationMode.GenerateChildrenOnly,
            3 => InheritanceGenerationMode.GenerateParentOnly,
            _ => null
        };

        ModelDocument source = _session.Document;
        string? sourceFolderId = Workspace.GetDocumentFolderId(this);

        if (ModelGenerationTargetKind == "PDM")
        {
            if (AuditLibraryBusy || IsAuditFieldLibraryOpen) return;
            var auditColumns = new PhysicalAuditColumnOptions(null, null,
                GenerationAuditFields.Where(row => row.IsSelected).Select(row => row.ToDefinition())
                    .Select(f => new PhysicalAuditField(f.Name, f.Code, f.Type, f.IsNullable, Length: f.Length, RawDataType: f.RawDataType, Precision: f.Precision, Scale: f.Scale)).ToList());
            if (auditColumns.Validate() is { } error)
            {
                ModelGenerationError = error;
                return;
            }
            if (source.ConceptualEntities.Count == 0 && source.LogicalEntities.Count == 0 && source.Tables.Count == 0)
            {
                ModelGenerationError = "当前模型中尚未定义任何概念实体（CDM）或逻辑实体（LDM），无法生成物理数据模型。";
                return;
            }

            if (GenerateAsNewModelDocument)
            {
                WorkbenchViewModel? target = null;
                if (UpdatingPdm)
                {
                    target = await ResolvePdmTargetAsync();
                    if (target is null || !IsModelGenerationOpen || !ReferenceEquals(source, CurrentDocument)) return;
                }

                ModelDocument standalonePdm;
                try { standalonePdm = GeneratePhysicalDocument(source, target?.CurrentDocument, overrideInh, auditColumns); }
                catch (InvalidOperationException ex) { ModelGenerationError = ex.Message; return; }
                if (target is not null)
                {
                    PreviewPdmUpdate(target, standalonePdm);
                    return;
                }

                standalonePdm.Id = Guid.NewGuid().ToString("N");
                standalonePdm.Kind = ModelKind.Physical;
                standalonePdm.DisplayName = targetName;
                standalonePdm.Diagrams.RemoveAll(d => d.Kind != DiagramKind.PhysicalEr);
                Diagram? pdmDiag = standalonePdm.Diagrams.FirstOrDefault(d => d.Id == standalonePdm.DefaultDiagramId)
                    ?? standalonePdm.Diagrams.FirstOrDefault();
                bool useFallback = pdmDiag?.Name == "逻辑转换物理视图" && standalonePdm.Diagrams.Count == 1;
                if (pdmDiag is not null)
                {
                    if (useFallback) pdmDiag.Name = $"{targetName} 物理图";
                    standalonePdm.DefaultDiagramId = pdmDiag.Id;
                }

                IsModelGenerationOpen = false;
                OpenDocument(standalonePdm, null, null, [], sourceFolderId,
                    prepare: vm => vm.SharedOrigin = SharedOrigin, isNew: true);
                if (Workspace.ActiveDocument is { } pdmTarget) Workspace.RegisterTargetModelLink(this, pdmTarget);
                if (ModelGenerationAutoLayout && Workspace.ActiveDocument is { } newVm)
                {
                    if (useFallback) newVm.AutoLayoutActiveDiagramCommand.Execute(null);
                    newVm.FitAllCanvasCommand.Execute(null);
                    newVm.StatusMessage = $"已从「{source.DisplayName}」一键生成物理模型「{targetName}」（{standalonePdm.Tables.Count} 张表，{standalonePdm.ForeignKeys.Count} 条外键，方言 {ModelGenerationDialect}）。";
                }
            }
            else
            {
                if (!TryBeginModelEdit("生成物理数据模型")) return;
                _session.ExecuteEdit("CDM/LDM 一步生成物理模型", doc =>
                {
                    PhysicalDatabaseTarget.Change(doc, ModelGenerationDialect);
                    ModelDocument step1 = doc.ConceptualEntities.Count > 0 ? _cdmToLdmTransformer.Transform(doc) : doc.Clone();
                    LogicalToPhysicalTransformer pdmTransformer = _ldmToPdmTransformer as LogicalToPhysicalTransformer ?? new LogicalToPhysicalTransformer();
                    step1.DefaultDiagramId = ActiveDiagramId;
                    ModelDocument step2 = pdmTransformer.Transform(step1, overrideInh, auditColumns);
                    CopyTransformedState(doc, step2);
                });

                IsModelGenerationOpen = false;
                Diagram? pdmDiag = _session.Document.Diagrams.FirstOrDefault(d => d.Id == _session.Document.DefaultDiagramId && d.Kind == DiagramKind.PhysicalEr)
                    ?? _session.Document.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.PhysicalEr);
                if (pdmDiag is not null) SwitchToDiagram(pdmDiag.Id);
                if (ModelGenerationAutoLayout)
                {
                    if (pdmDiag?.Name == "逻辑转换物理视图") AutoLayoutActiveDiagram();
                    FitAllCanvasCommand.Execute(null);
                }
                StatusMessage = $"已在当前工作区同步生成物理模型（{_session.Document.Tables.Count} 张表，{_session.Document.ForeignKeys.Count} 条外键）。";
            }

            return;
        }

        if (ModelGenerationTargetKind == "LDM")
        {
            if (source.ConceptualEntities.Count == 0)
            {
                ModelGenerationError = "当前模型中尚未定义任何概念实体（CDM），无法生成逻辑数据模型。";
                return;
            }

            if (GenerateAsNewModelDocument)
            {
                ModelDocument converted = _cdmToLdmTransformer.Transform(source);
                ModelDocument standaloneLdm = converted.Clone();
                standaloneLdm.Id = Guid.NewGuid().ToString("N");
                standaloneLdm.Kind = ModelKind.Logical;
                standaloneLdm.DisplayName = targetName;
                standaloneLdm.Diagrams.RemoveAll(d => d.Kind != DiagramKind.LogicalEr);
                Diagram? ldmDiag = standaloneLdm.Diagrams.FirstOrDefault();
                if (ldmDiag is not null)
                {
                    ldmDiag.Name = $"{targetName} 逻辑图";
                    standaloneLdm.DefaultDiagramId = ldmDiag.Id;
                }

                IsModelGenerationOpen = false;
                OpenDocument(standaloneLdm, null, null, [], sourceFolderId, isNew: true);
                if (Workspace.ActiveDocument is { } ldmTarget) Workspace.RegisterTargetModelLink(this, ldmTarget);
                if (ModelGenerationAutoLayout && Workspace.ActiveDocument is { } newVm)
                {
                    newVm.AutoLayoutActiveDiagramCommand.Execute(null);
                    newVm.FitAllCanvasCommand.Execute(null);
                    newVm.StatusMessage = $"已从「{source.DisplayName}」生成逻辑模型「{targetName}」（{standaloneLdm.LogicalEntities.Count} 个逻辑实体，{standaloneLdm.LogicalInheritances.Count} 条继承）。";
                }
            }
            else
            {
                IsModelGenerationOpen = false;
                TransformConceptualToLogical();
            }

            return;
        }

        // OOM 生成（若源模型是 CDM/LDM，自动串联转至 PDM 后生成 OOM 类图）
        if (source.Tables.Count == 0 && source.LogicalEntities.Count == 0 && source.ConceptualEntities.Count == 0)
        {
            ModelGenerationError = "当前模型中无表或实体定义，无法生成面向对象类模型（OOM）。";
            return;
        }

        if (GenerateAsNewModelDocument)
        {
            ModelDocument working = source.Clone();
            if (working.Tables.Count == 0)
            {
                if (working.ConceptualEntities.Count > 0) working = _cdmToLdmTransformer.Transform(working);
                if (working.LogicalEntities.Count > 0) working = _ldmToPdmTransformer.Transform(working);
            }

            ModelDocument converted = _pdmToOomTransformer.Transform(working);
            ModelDocument standaloneOom = converted.Clone();
            standaloneOom.Id = Guid.NewGuid().ToString("N");
            standaloneOom.Kind = ModelKind.ObjectOriented;
            standaloneOom.DisplayName = targetName;
            standaloneOom.Diagrams.RemoveAll(d => d.Kind != DiagramKind.UmlClass);
            Diagram? oomDiag = standaloneOom.Diagrams.FirstOrDefault();
            if (oomDiag is not null)
            {
                oomDiag.Name = $"{targetName} 类图";
                standaloneOom.DefaultDiagramId = oomDiag.Id;
            }

            IsModelGenerationOpen = false;
            OpenDocument(standaloneOom, null, null, [], sourceFolderId, isNew: true);
            if (Workspace.ActiveDocument is { } oomTarget) Workspace.RegisterTargetModelLink(this, oomTarget);
            if (ModelGenerationAutoLayout && Workspace.ActiveDocument is { } newVm)
            {
                newVm.AutoLayoutActiveDiagramCommand.Execute(null);
                newVm.FitAllCanvasCommand.Execute(null);
                newVm.StatusMessage = $"已生成面向对象模型「{targetName}」（{standaloneOom.OomClassifiers.Count} 个 UML 类）。";
            }
        }
        else
        {
            IsModelGenerationOpen = false;
            TransformPhysicalToOom();
        }
    }

    /// <summary>将转换结果同步回当前工作区文档（保留原文档 ID、名称与未受影响的模型层）。</summary>
    private static void CopyTransformedState(ModelDocument target, ModelDocument source)
    {
        target.Schemas = source.Schemas;
        target.LogicalEntities = source.LogicalEntities;
        target.LogicalRelationships = source.LogicalRelationships;
        target.LogicalInheritances = source.LogicalInheritances;
        target.Tables = source.Tables;
        target.ForeignKeys = source.ForeignKeys;
        target.Diagrams = source.Diagrams;
        target.DefaultDiagramId = source.DefaultDiagramId;
    }
}
