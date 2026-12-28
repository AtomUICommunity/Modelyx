using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>当前模型对象的属性草稿，由对应的视图模板呈现。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsObjectPropertiesOpen))]
    private object? _objectProperties;

    /// <summary>模型对象属性窗口打开时禁止背景编辑和快捷键。</summary>
    public bool IsObjectPropertiesOpen => ObjectProperties is not null;

    private bool CanOpenObjectProperties => !IsConnectionEditOpen && !IsObjectPropertiesOpen && !IsTablePropertiesOpen && !IsDatabaseGenerationOpen
        && !IsCheckModelOpen && !IsFileDialogOpen && !PrintPreview.IsOpen && !IsQuickPaletteOpen && !IsModelGenerationOrRenameOpen;

    private void CloseObjectProperties() => ObjectProperties = null;

    /// <summary>从对象检查器进入选中 UML 用例或参与者的详细属性。</summary>
    [RelayCommand]
    private void EditSelectedUmlObject()
    {
        if (SelectedOomClassifierId is { } id) OpenModelProperties("OomClassifier", id);
    }

    /// <summary>从实体检查器进入所选实体的属性清单。</summary>
    [RelayCommand]
    private void EditConceptualAttributes()
    {
        if (SelectedCdmEntityId is { } id && OpenModelProperties("CdmEntity", id) &&
            ObjectProperties is ConceptualEntityPropertiesViewModel sheet) sheet.SelectedTab = 1;
    }

    /// <summary>按树节点或图元的具体类型、稳定标识打开属性，可直接定位某一行。</summary>
    private bool OpenModelProperties(string category, string id, string? memberId = null)
    {
        if (!CanOpenObjectProperties) return false;
        var doc = _session.Document;
        var externalModels = Workspace.Documents
            .Where(vm => vm != this && vm.SharedOrigin == SharedOrigin)
            .Select(vm => vm.CurrentDocument)
            .ToList();
        ObjectProperties = category switch
        {
            "ModelRelation" or "ForeignKey" when ExtendedObjectPropertiesViewModel.HasModelRelation(doc, id) =>
                new ExtendedObjectPropertiesViewModel(_session, "ModelRelation", id, CloseObjectProperties),
            "CdmEntity" when doc.FindConceptualEntity(id) is { } entity =>
                new ConceptualEntityPropertiesViewModel(_session, entity, memberId, CloseObjectProperties, externalModels, () => Workspace.EnforceUniqueCodes),
            "LogicalEntity" when doc.FindLogicalEntity(id) is { } logical =>
                new LogicalEntityPropertiesViewModel(_session, logical, memberId, CloseObjectProperties, externalModels, () => Workspace.EnforceUniqueCodes),
            "BpmNode" when doc.FindBpmNode(id) is { } node =>
                new ModelObjectPropertiesViewModel(_session, node, CloseObjectProperties),
            "BpmParticipant" when doc.BpmLanes.Any(l => l.Id == id) =>
                new ExtendedObjectPropertiesViewModel(_session, category, id, CloseObjectProperties),
            "OomClassifier" when doc.FindOomClassifier(id) is { } classifier =>
                new ModelObjectPropertiesViewModel(_session, classifier, memberId, CloseObjectProperties),
            "XsmItem" when doc.XsmItems.Any(n => n.Id == id) => new ExtendedObjectPropertiesViewModel(_session, category, id, CloseObjectProperties),
            "EamNode" when doc.EamNodes.Any(n => n.Id == id) => new ExtendedObjectPropertiesViewModel(_session, category, id, CloseObjectProperties),
            "DmmNode" when doc.DmmNodes.Any(n => n.Id == id) => new ExtendedObjectPropertiesViewModel(_session, category, id, CloseObjectProperties),
            "Requirement" when doc.Requirements.Any(n => n.Id == id) => new ExtendedObjectPropertiesViewModel(_session, category, id, CloseObjectProperties),
            "ProjectDocument" when doc.ProjectDocuments.Any(n => n.Id == id) => new ExtendedObjectPropertiesViewModel(_session, category, id, CloseObjectProperties),
            "DatabaseView" when doc.Views.Any(n => n.Id == id) => new ExtendedObjectPropertiesViewModel(_session, category, id, CloseObjectProperties),
            "StoredProcedure" when doc.StoredProcedures.Any(n => n.Id == id) => new ExtendedObjectPropertiesViewModel(_session, category, id, CloseObjectProperties),
            _ => null
        };
        return IsObjectPropertiesOpen;
    }

    /// <summary>激活已经包含该对象的图纸，并定位对象；无图元的模型对象仍能从树中编辑。</summary>
    private void LocateBrowserSymbol(string objectId)
    {
        var diagrams = CurrentDocument.Diagrams;
        bool ContainsObject(Diagram d) => d.NodeSymbols.Any(n => n.ModelObjectId == objectId) || d.TableSymbols.Any(s => s.TableId == objectId);
        var diagram = diagrams.FirstOrDefault(d => d.Id == ActiveDiagramId && ContainsObject(d)) ?? diagrams.FirstOrDefault(ContainsObject);
        if (diagram is null) { ClearInspectorSelection(); return; }
        if (diagram.Id != ActiveDiagramId) SwitchToDiagram(diagram.Id);
        SelectSymbol(diagram.NodeSymbols.FirstOrDefault(n => n.ModelObjectId == objectId)?.Id ?? diagram.TableSymbols.First(s => s.TableId == objectId).Id);
    }

    private static string? PropertyCategory(DiagramSymbolKind kind) => kind switch
    {
        DiagramSymbolKind.ConceptualEntity => "CdmEntity",
        DiagramSymbolKind.LogicalEntity => "LogicalEntity",
        DiagramSymbolKind.BpmStart or DiagramSymbolKind.BpmEnd or DiagramSymbolKind.BpmProcess or DiagramSymbolKind.BpmSubProcess
            or DiagramSymbolKind.BpmDecision or DiagramSymbolKind.BpmSynchronization or DiagramSymbolKind.BpmResource
            or DiagramSymbolKind.BpmVariable or DiagramSymbolKind.BpmBoundaryEvent or DiagramSymbolKind.BpmMessageFormat
            or DiagramSymbolKind.BpmChoreographyTask or DiagramSymbolKind.BpmConversationNode or DiagramSymbolKind.BpmProcessShortcut
            or DiagramSymbolKind.BpmFileObject or DiagramSymbolKind.BpmExtendedObject => "BpmNode",
        DiagramSymbolKind.BpmParticipant => "BpmParticipant",
        DiagramSymbolKind.InheritanceHub => "ModelRelation",
        DiagramSymbolKind.UmlClassifier or DiagramSymbolKind.UmlActor or DiagramSymbolKind.UmlUseCase or DiagramSymbolKind.UmlLifeline
            or DiagramSymbolKind.UmlState or DiagramSymbolKind.UmlInitialState or DiagramSymbolKind.UmlFinalState
            or DiagramSymbolKind.UmlActivityAction or DiagramSymbolKind.UmlComponent or DiagramSymbolKind.UmlNode => "OomClassifier",
        DiagramSymbolKind.XsmElement or DiagramSymbolKind.XsmComplexType or DiagramSymbolKind.XsmAny or DiagramSymbolKind.XsmAttribute
            or DiagramSymbolKind.XsmAttributeGroup or DiagramSymbolKind.XsmGroup or DiagramSymbolKind.XsmGroupParticle or DiagramSymbolKind.XsmSimpleType => "XsmItem",
        DiagramSymbolKind.EamNode => "EamNode",
        DiagramSymbolKind.DmmSource or DiagramSymbolKind.DmmTransform or DiagramSymbolKind.DmmTarget or DiagramSymbolKind.DmmObject => "DmmNode",
        DiagramSymbolKind.ProjectDocument => "ProjectDocument",
        DiagramSymbolKind.DatabaseView => "DatabaseView",
        _ => null
    };
}
