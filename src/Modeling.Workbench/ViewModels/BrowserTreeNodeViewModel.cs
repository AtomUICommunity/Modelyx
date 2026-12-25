using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示左侧 层级对象浏览器（Object Browser）中的单个树节点（工作区 → 模型 → 图纸/表→列/键/索引/CDM/LDM/BPM/OOM/XSM/EAM/RQM）。
/// </summary>
public sealed partial class BrowserTreeNodeViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isExpanded;

    /// <summary>
    /// 初始化对象浏览器树节点视图模型。
    /// </summary>
    /// <param name="category">节点语义类别（如 Folder、Diagram、Table、Column、CdmEntity、BpmNode、OomClassifier 等）。</param>
    /// <param name="objectId">关联领域对象的稳定标识（文件夹节点可为空）。</param>
    /// <param name="title">节点主显示标题。</param>
    /// <param name="subtitle">节点副说明（如字段类型、数量汇总）。</param>
    /// <param name="badgeText">节点短标签（如 PDM/TBL/COL/PK/FK/BPM/UML/XSM/EAM/RQM）。</param>
    /// <param name="badgeColor">短标签强调色。</param>
    /// <param name="isExpanded">是否默认展开子节点。</param>
    public BrowserTreeNodeViewModel(
        string category,
        string objectId,
        string title,
        string subtitle = "",
        string badgeText = "",
        string badgeColor = "#1677FF",
        bool isExpanded = false)
    {
        Category = category;
        ObjectId = objectId;
        Title = title;
        Subtitle = subtitle;
        BadgeText = badgeText;
        BadgeColor = badgeColor;
        _isExpanded = isExpanded;
    }

    /// <summary>获取节点类别标识，用于定位和联动选中。</summary>
    public string Category { get; }

    /// <summary>获取关联模型对象或图纸的稳定标识。</summary>
    public string ObjectId { get; }

    /// <summary>获取主显示标题。</summary>
    public string Title { get; }

    /// <summary>内置图纸名称自带类型前缀，目录已有徽标时只显示一次。保留原名用于搜索、重命名和保存。</summary>
    public string DisplayTitle => IsDiagramNode && HasBadge && Title.StartsWith($"{BadgeText} · ", StringComparison.Ordinal)
        ? Title[(BadgeText.Length + 3)..] : Title;

    /// <summary>获取副文本说明。</summary>
    public string Subtitle { get; }

    /// <summary>节点未显示的可搜索名称或代码，例如物理列的中文名。</summary>
    internal string? SearchAlias { get; init; }

    /// <summary>概念关系在所有概念图上都没有对应图符，仍可在模型中查看属性并参与转换。</summary>
    public bool IsUndrawnRelationship { get; init; }

    /// <summary>仅实体关系和外键支持按模型标识删除，继承、流程等仍使用各自的操作。</summary>
    public bool CanDeleteRelation { get; init; }

    /// <summary>获取类型徽标文字。</summary>
    public string BadgeText { get; }

    /// <summary>获取类型徽标颜色。</summary>
    public string BadgeColor { get; }

    /// <summary>工作区节点所属的打开会话。同一文件的两份副本也可独立定位和编辑。</summary>
    internal WorkbenchViewModel? Owner { get; set; }

    /// <summary>已打开成员对应的 PRJ 会话，负责项目条目的属性操作。</summary>
    internal WorkbenchViewModel? ProjectOwner { get; set; }

    /// <summary>已打开成员在 PRJ 中的登记标识，区别于模型文件自身的标识。</summary>
    internal string? ProjectMemberId { get; set; }

    /// <summary>工程成员的完整登记路径，供悬停查看，避免长路径挤占模型名的位置。</summary>
    public string? ProjectLocation { get; internal set; }

    /// <summary>项目树中对应的原生虚拟目录，工程根对应空路径。</summary>
    internal string[] ProjectFolderPath { get; init; } = [];

    /// <summary>仅在可编辑的本地项目及其原生目录中提供添加入口。</summary>
    public bool CanAddProjectMember => Category is "Model" or "ProjectFolder" && Owner is { CanAddProjectMember: true };

    /// <summary>右键菜单直接使用所属项目会话，避免误改当前激活的其他模型。</summary>
    public System.Windows.Input.ICommand? AddProjectMemberCommand => CanAddProjectMember ? Owner?.AddProjectMemberCommand : null;

    /// <summary>引用行仅在提示中显示路径，模型行仍显示数据库等简短副标题。</summary>
    public bool HasSubtitle => Category != "ProjectDocument" && !string.IsNullOrWhiteSpace(Subtitle);

    /// <summary>获取是否存在徽标文本。</summary>
    public bool HasBadge => !string.IsNullOrWhiteSpace(BadgeText);

    /// <summary>可从此节点打开物理表属性页；列可直接定位到列清单。</summary>
    public bool HasTableProperties => Category is "Column" or "Key" or "Index" || (Category == "Table" && BadgeText == "TBL");

    /// <summary>树中的对象与成员可通过双击、右键或键盘进入所属属性窗口。</summary>
    public bool HasObjectProperties => IsProjectMember || HasTableProperties || Category is "CdmEntity" or "CdmAttribute" or "BpmNode" or "BpmParticipant"
        or "OomClassifier" or "OomAttribute" or "OomOperation" or "LogicalEntity" or "LogicalAttribute" or "LogicalIdentifier"
        or "XsmItem" or "EamNode" or "DmmNode" or "Requirement" or "DatabaseView" or "StoredProcedure" or "ForeignKey" or "ModelRelation";

    /// <summary>是否支持通过右键菜单或 F2 键直接重命名（工作区目录、模型、图纸及核心建模对象）。</summary>
    public bool CanRename => Category is "WorkspaceFolder" or "PhysicalPackage" or "Model" or "Diagram" or "ModelDiagram" or "CdmEntity" or "LogicalEntity"
        || Category == "Table" && BadgeText == "TBL";

    /// <summary>物理模型或物理包的右键菜单可在相应作用域建立原生子包。</summary>
    public bool CanCreatePhysicalPackage => Category == "PhysicalPackage" || (Category == "Model" && (BadgeText == "PDM" || BadgeText == "工程" && Owner?.CurrentDocument.Diagrams.Any(d => d.Kind == Modeling.Domain.Diagrams.DiagramKind.PhysicalEr) == true));

    /// <summary>是否为原生物理包，可使用专门的空包删除命令。</summary>
    public bool IsPhysicalPackage => Category == "PhysicalPackage";

    /// <summary>项目成员双击打开其引用文件，属性入口仍可编辑项目中登记的信息。</summary>
    public bool IsProjectMember => Category == "ProjectDocument" || ProjectOwner != null;

    /// <summary>显示已实现的删除或关闭入口，表节点使用现有的级联影响确认。</summary>
    public bool CanDeleteOrClose => IsWorkspaceFolder || IsDiagramNode || IsModelNode || Category == "Table" && BadgeText == "TBL";

    /// <summary>是否允许在该节点下新建子目录（工作区根或目录节点）。</summary>
    public bool CanCreateSubFolder => Category is "WorkspaceRoot" or "WorkspaceFolder";

    /// <summary>是否为工作区目录节点。</summary>
    public bool IsWorkspaceFolder => Category == "WorkspaceFolder";

    /// <summary>是否为模型节点（可触发新建图纸、重命名、CDM→PDM 生成与关闭）。</summary>
    public bool IsModelNode => Category == "Model";

    /// <summary>是否为图纸节点（可直接打开、重命名与删除）。</summary>
    public bool IsDiagramNode => Category is "Diagram" or "ModelDiagram";

    /// <summary>关联对象优先按稳定标识恢复，文件夹按徽标或包路径恢复。</summary>
    internal string StateKey => Category + "|" + (ObjectId.Length > 0 ? ObjectId : BadgeText == "PKG" ? Title : BadgeText);

    internal IEnumerable<BrowserTreeNodeViewModel> DescendantsAndSelf()
    {
        yield return this;
        foreach (var child in Children)
            foreach (var item in child.DescendantsAndSelf()) yield return item;
    }

    /// <summary>获取下级子节点集合。</summary>
    public ObservableCollection<BrowserTreeNodeViewModel> Children { get; } = [];
}
