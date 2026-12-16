using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>仅物理、概念和逻辑 ER 图支持切换关系记法。</summary>
    public bool HasRelationshipNotation => ActiveDiagramKind is DiagramKind.PhysicalEr or DiagramKind.ConceptualEr or DiagramKind.LogicalEr;

    /// <summary>指示当前图纸的菜单选中状态。</summary>
    public bool UsesCrowFootNotation => CanvasDisplayPreferences.RelationshipNotation == RelationshipNotation.CrowFoot;

    /// <summary>指示当前 ER 图是否采用端点间直线；正交模式保留导入的或手动设置的折点。</summary>
    public bool UsesDirectRelationshipLines => CanvasDisplayPreferences.LineRoutingStyle == "Direct";

    /// <summary>画布按钮显示当前记法，用户可直接点击切换。</summary>
    public string RelationshipNotationLabel => UsesCrowFootNotation ? "连线：乌鸦脚" : "连线：箭头";

    /// <summary>从画布工具条切换到另一种关系表示。</summary>
    [RelayCommand]
    private void ToggleRelationshipNotation() => SetRelationshipNotation(UsesCrowFootNotation ? RelationshipNotation.Arrow : RelationshipNotation.CrowFoot);

    /// <summary>在直线和正交折线之间切换，图符保存的原始折点可在切回后继续编辑。</summary>
    /// <param name="style">菜单提供的 Direct 或 Orthogonal 路径类型。</param>
    [RelayCommand]
    private void SetRelationshipRouting(string style)
    {
        if (!Workspace.HasDocuments || !HasRelationshipNotation || ActiveDiagramId == null ||
            style is not ("Direct" or "Orthogonal") || CanvasDisplayPreferences.LineRoutingStyle == style) return;
        var preference = CanvasDisplayPreferences.Clone();
        preference.LineRoutingStyle = style;
        _session.UpdateDiagramDisplayPreferences(ActiveDiagramId, preference);
        StatusMessage = style == "Direct" ? "当前图纸的关系使用直线。" : "当前图纸的关系使用折线。";
    }

    /// <summary>更新当前图纸的记法，将一次有效变更放入文档的撤销栈。</summary>
    /// <param name="notation">用户在视图菜单或画布上选择的记法。</param>
    [RelayCommand]
    private void SetRelationshipNotation(RelationshipNotation notation)
    {
        if (!Workspace.HasDocuments || !HasRelationshipNotation || ActiveDiagramId == null ||
            !Enum.IsDefined(notation) || CanvasDisplayPreferences.RelationshipNotation == notation) return;
        var preference = CanvasDisplayPreferences.Clone();
        preference.RelationshipNotation = notation;
        _session.UpdateDiagramDisplayPreferences(ActiveDiagramId, preference);
        StatusMessage = notation == RelationshipNotation.CrowFoot ? "当前图纸已使用乌鸦脚记法。" : "当前图纸已使用箭头记法。";
    }
}
