using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Application.Diff;
using Modeling.Application.Sessions;
using Modeling.Application.Transform;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>独立生成只提取一个来源层，混合工程以当前逻辑图或概念图为准。</summary>
    private ModelKind GenerationSourceKind => CurrentDocument.LogicalEntities.Count > 0 &&
        (IsLdmDiagram || CurrentDocument.ConceptualEntities.Count == 0) ? ModelKind.Logical :
        CurrentDocument.ConceptualEntities.Count > 0 ? ModelKind.Conceptual : ModelKind.Physical;

    /// <summary>提示当前会参与转换的模型层。</summary>
    public string PdmSourceLabel => Localization.UiText.Format("SourceModel", ShortModelKindCode(GenerationSourceKind));

    /// <summary>第一项始终允许另建独立文件。</summary>
    [ObservableProperty] private IReadOnlyList<PdmGenerationTarget> _pdmTargets = [];

    /// <summary>选择唯一匹配的目标，多个匹配时由用户指定。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UpdatingPdm)), NotifyPropertyChangedFor(nameof(GenerationAction))]
    private PdmGenerationTarget? _selectedPdmTarget;

    /// <summary>更新已有模型时沿用目标的名称、数据库和图纸。</summary>
    public string GenerationAction => UpdatingPdm ? "预览差异" : "开始生成";

    /// <summary>只有独立生成且已选择现有物理模型时进入更新模式。</summary>
    public bool UpdatingPdm => IsGeneratingPdm && GenerateAsNewModelDocument && SelectedPdmTarget?.DocumentId is not null;

    /// <summary>按本机源文件路径和稳定标识分隔生成记录。团队文件和网页不访问此记录。</summary>
    private string? PdmHistoryFile(ModelKind kind)
    {
        if (SharedOrigin is not null || OperatingSystem.IsBrowser() || Workspace.GenerationHistoryDirectory is not { } folder ||
            _session.FilePath is not { } path || !Path.IsPathFullyQualified(path)) return null;
        string fullPath = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows()) fullPath = fullPath.ToUpperInvariant();
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}|{CurrentDocument.Id}|{fullPath}")));
        return Path.Combine(folder, key + ".json");
    }

    /// <summary>源和目标任一保存时补记对应文件，避免依赖保存先后顺序。</summary>
    private void RememberPdmFiles()
    {
        if (SharedOrigin is not null || Workspace.GenerationHistoryDirectory is null) return;
        foreach (var source in Workspace.Documents.Where(vm => vm.SharedOrigin is null))
        foreach (var target in Workspace.GetTargetModels(source))
        {
            if (source != this && target != this || target.SharedOrigin is not null ||
                target.CurrentDocument.GeneratedFromKind is not { } kind ||
                target.CurrentDocument.GeneratedFromDocumentId != source.CurrentDocument.Id ||
                target._session.FilePath is not { } destination || !Path.IsPathFullyQualified(destination) ||
                source.PdmHistoryFile(kind) is not { } file) continue;
            try
            {
                if (source == this && File.Exists(file)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                string temp = file + "." + Guid.NewGuid().ToString("N");
                File.WriteAllText(temp, JsonSerializer.Serialize(new[] { target.CurrentDocument.Id, destination }, PreferenceJsonContext.Default.StringArray));
                File.Move(temp, file, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                StatusMessage += "。未能保存生成记录，下次可手动打开两个模型以恢复关联。";
            }
        }
    }

    /// <summary>从已打开的模型和上次保存的本机目标建立候选，不根据文件名猜测。</summary>
    private void ConfigurePdmTargets()
    {
        OnPropertyChanged(nameof(PdmSourceLabel));
        List<PdmGenerationTarget> options = [new(Localization.UiText.Get("SeparatePdm"), null, null, null)];
        foreach (var vm in Workspace.GetTargetModels(this).Where(vm => vm.SharedOrigin == SharedOrigin && MatchesPdm(vm.CurrentDocument)))
            options.Add(new(Localization.UiText.Format("UpdatePdm", vm.DocumentDisplayName), vm, vm._session.FilePath ?? vm.SharedRelativePath, vm.CurrentDocument.Id));

        if (PdmHistoryFile(GenerationSourceKind) is { } file && File.Exists(file))
        {
            try
            {
                if (JsonSerializer.Deserialize(File.ReadAllText(file), PreferenceJsonContext.Default.StringArray) is [string id, string path] &&
                    Path.IsPathFullyQualified(path) && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                    !options.Any(o => SamePath(o.Path, path)))
                    options.Add(new(Localization.UiText.Format("ReopenPdm", Path.GetFileName(path)), null, path, id));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                ModelGenerationError = "无法读取上次生成记录，请先手动打开原目标。";
            }
        }
        AddNativePdmTargets(options);
        PdmTargets = options;
        SelectedPdmTarget = options.Count == 2 ? options[1] : options[0];
    }

    private static bool SamePath(string? first, string second) => string.Equals(first, second,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>同时核对模型类型、来源层和文档 ID，避免在同名但来源不同的文件上合并。</summary>
    private bool MatchesPdm(ModelDocument doc) => doc.Kind == ModelKind.Physical &&
        doc.GeneratedFromKind == GenerationSourceKind && doc.GeneratedFromDocumentId == CurrentDocument.Id &&
        doc.Id != CurrentDocument.Id && doc.Diagrams.Any(d => d.Kind == DiagramKind.PhysicalEr);

    /// <summary>由用户显式确认上次保存的目标后再读取，丢失或被替换时停止，不新建同名文件。</summary>
    private async Task<WorkbenchViewModel?> ResolvePdmTargetAsync()
    {
        var choice = SelectedPdmTarget!;
        if (choice.Native) return await ResolveNativePdmAsync(choice);
        if (choice.Editor is { } open && Workspace.Documents.Contains(open) && open.SharedOrigin == SharedOrigin &&
            open.CurrentDocument.Id == choice.DocumentId && MatchesPdm(open.CurrentDocument)) return open;
        if (choice.Editor is null && choice.Path is { } path && SharedOrigin is null && !OperatingSystem.IsBrowser())
        {
            try
            {
                string content = await ReadModelFileAsync(path);
                var loaded = _serializer.DeserializeFromJson(content);
                if (!IsModelGenerationOpen || choice != SelectedPdmTarget || !Workspace.Documents.Contains(this)) return null;
                if (!loaded.IsFutureSchemaVersion && loaded.Document is not null && loaded.Document.Id == choice.DocumentId && MatchesPdm(loaded.Document) &&
                    !Workspace.Documents.Any(vm => SamePath(vm._sourceFile, path)))
                    return OpenDocument(loaded.Document, path, path, loaded.Diagnostics, Workspace.GetDocumentFolderId(this),
                        prepare: vm => vm._jsonContent = content);
            }
            catch (Exception ex)
            {
                ModelGenerationError = $"未能打开原目标，请检查文件位置或手动打开。{ex.Message}";
                return null;
            }
        }
        ModelGenerationError = "目标已关闭、被替换或来源不匹配。请重新打开正确的目标并重试。";
        return null;
    }

    /// <summary>从空白物理层生成，更新时仅带入目标已有的物理对象，按稳定血缘匹配。</summary>
    private ModelDocument GeneratePhysicalDocument(ModelDocument source, ModelDocument? previous,
        InheritanceGenerationMode? mode, PhysicalAuditColumnOptions audit)
    {
        var kind = GenerationSourceKind;
        var working = kind == ModelKind.Physical ? source.Clone() : new ModelDocument
        {
            Id = source.Id,
            Kind = kind,
            DefaultDiagramId = ActiveDiagramId ?? source.DefaultDiagramId,
            Diagrams = source.Diagrams.Where(d => d.Kind == (kind == ModelKind.Conceptual
                ? DiagramKind.ConceptualEr : DiagramKind.LogicalEr)).Select(d => d.Clone()).ToList(),
            TargetDialect = source.TargetDialect,
            TargetDialectVersion = source.TargetDialectVersion,
            TargetDialectVersions = new(source.TargetDialectVersions),
            Schemas = [.. source.Schemas]
        };
        if (kind == ModelKind.Conceptual)
        {
            working.DataItems = source.DataItems;
            working.ConceptualEntities = source.ConceptualEntities;
            working.ConceptualRelationships = source.ConceptualRelationships;
            working.ConceptualInheritances = source.ConceptualInheritances;
            working = _cdmToLdmTransformer.Transform(working);
        }
        else if (kind == ModelKind.Logical)
        {
            working.LogicalEntities = source.LogicalEntities;
            working.LogicalRelationships = source.LogicalRelationships;
            working.LogicalInheritances = source.LogicalInheritances;
        }

        PhysicalDatabaseTarget.Change(working, previous?.TargetDialect ?? ModelGenerationDialect);
        bool native = previous != null && !MatchesPdm(previous) && IsLinkedNativePdm(previous);
        if (previous is not null && !native)
        {
            var entities = working.LogicalEntities.Select(e => e.Id).ToHashSet();
            var relations = working.LogicalRelationships.Select(r => r.Id).ToHashSet();
            working.Tables = previous.Tables.Where(t => string.IsNullOrEmpty(t.SourceObjectId) || entities.Contains(t.SourceObjectId)).ToList();
            working.ForeignKeys = previous.ForeignKeys.Where(f => string.IsNullOrEmpty(f.SourceObjectId) ||
                relations.Contains(f.SourceObjectId) || working.LogicalInheritances.Any(i =>
                    f.SourceObjectId == $"INH:{i.Id}:{f.ChildTableId}" && working.Tables.Any(t =>
                        t.Id == f.ChildTableId && i.ChildEntityIds.Contains(t.SourceObjectId!)))).ToList();
        }

        var transformer = _ldmToPdmTransformer as LogicalToPhysicalTransformer ?? new LogicalToPhysicalTransformer();
        var result = transformer.Transform(working, mode, native ? null : audit);
        if (native) return NativePdmUpdate.Build(previous!, result, audit,
            column => _ddlRegistry.FormatColumnType(result.TargetDialect, column));
        if (previous is not null)
        {
            var proposed = previous.Clone();
            proposed.Tables = result.Tables;
            proposed.ForeignKeys = result.ForeignKeys;
            PhysicalDiagramProjection.Merge(proposed, result);
            return proposed;
        }
        result.GeneratedFromDocumentId = kind == ModelKind.Physical ? null : source.Id;
        result.GeneratedFromKind = kind == ModelKind.Physical ? null : kind;
        result.ConceptualEntities.Clear();
        result.ConceptualRelationships.Clear();
        result.ConceptualInheritances.Clear();
        result.DataItems.Clear();
        result.LogicalEntities.Clear();
        result.LogicalRelationships.Clear();
        result.LogicalInheritances.Clear();
        return result;
    }

    /// <summary>切换至已有页签，只展示差异，复用既有勾选、引用校验和单步撤销流程。</summary>
    private void PreviewPdmUpdate(WorkbenchViewModel target, ModelDocument proposal)
    {
        var diff = _diffService.CompareDocuments(target.CurrentDocument, proposal, DiffMatchStrategy.ByStableId,
            $"{ShortModelKindCode(GenerationSourceKind)} 生成 · {DocumentDisplayName}");
        PhysicalDiagramProjection.AddDiagramChanges(diff, target.CurrentDocument, proposal);
        IsModelGenerationOpen = false;
        Workspace.RegisterTargetModelLink(this, target);
        Workspace.ActiveDocument = target;
        target.LoadDiffPreview(diff);
        target.IsBottomDrawerVisible = true;
        target.SelectedBottomTabIndex = 2;
        target.StatusMessage = diff.Items.Count == 0 ? "目标物理模型已是最新版本。" :
            $"目标物理模型有 {diff.Items.Count} 项差异。请勾选需要的变更，应用后再保存。";
    }
}
