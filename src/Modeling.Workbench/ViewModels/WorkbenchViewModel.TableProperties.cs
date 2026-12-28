using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Domain.Physical;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    /// <summary>当前打开的表属性窗口及其未提交草稿，关闭后释放。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsTablePropertiesOpen))]
    private TablePropertiesViewModel? _tableProperties;

    /// <summary>表属性打开期间，背景菜单和画布不接收编辑命令。</summary>
    public bool IsTablePropertiesOpen => TableProperties is not null;

    /// <summary>画布右键菜单使用实际命中的符号，空白处禁用属性。</summary>
    [RelayCommand(CanExecute = nameof(HasContextTarget))]
    private void OpenCanvasContextProperties(string? symbolId) => HandleCanvasDoubleClick(symbolId);

    /// <summary>判断右键处是否为可定位的符号。</summary>
    private static bool HasContextTarget(string? symbolId) => !string.IsNullOrEmpty(symbolId);

    /// <summary>从树节点定位表或列。分组、索引、键和空白位置不能误打开上一张表。</summary>
    /// <param name="node">实际收到用户操作的浏览器节点。</param>
    [RelayCommand]
    private void OpenBrowserProperties(BrowserTreeNodeViewModel? node)
    {
        if (node is { ProjectOwner: { } project, ProjectMemberId: { } projectMemberId })
        {
            Workspace.ActiveDocument = project;
            project.OpenModelProperties("ProjectDocument", projectMemberId);
            return;
        }

        if (node?.Owner is { } owner && owner != this)
        {
            Workspace.ActiveDocument = owner;
            owner.OpenBrowserProperties(node);
            return;
        }
        if (node is { Category: "Table", BadgeText: "TBL" })
            OpenTableProperties(node.ObjectId);
        else if (node is { Category: "Column" or "Key" or "Index" } && node.ObjectId.Split('|', 2) is [var tableId, var objectId])
            OpenTableProperties(tableId, objectId);
        else if (node is { Category: "CdmAttribute" or "OomAttribute" or "OomOperation" or "LogicalAttribute" or "LogicalIdentifier" }
                 && node.ObjectId.Split('|', 2) is [var ownerId, var memberId])
            OpenModelProperties(node.Category switch { "CdmAttribute" => "CdmEntity", "LogicalAttribute" or "LogicalIdentifier" => "LogicalEntity", _ => "OomClassifier" }, ownerId, memberId);
        else if (node is { HasObjectProperties: true })
            OpenModelProperties(node.Category, node.ObjectId);
    }

    /// <summary>通过模型检查结果、画布或浏览器打开同一个表属性编辑器。</summary>
    /// <param name="tableId">物理表稳定标识。</param>
    /// <param name="columnId">需要在列页签中定位的列，未给定时打开常规页签。</param>
    internal void OpenTableProperties(string tableId, string? columnId = null)
    {
        if (!CanOpenObjectProperties
            || _session.Document.FindTable(tableId) is not Table table) return;
        FocusTable(tableId);
        if (columnId is not null)
        {
            if (SelectedTableColumns.FirstOrDefault(c => c.Id == columnId) is { } selectedColumn) SelectedColumnItem = selectedColumn;
            SelectedInspectorKey = SelectedTableKeys.FirstOrDefault(k => k.Id == columnId);
            SelectedInspectorIndex = SelectedTableIndexes.FirstOrDefault(i => i.Id == columnId);
            TableInspectorTab = SelectedInspectorKey is not null || SelectedInspectorIndex is not null ? 1 : 0;
        }
        var sheet = CreateTableDraft(table, table.Columns.Any(c => c.Id == columnId) ? columnId : null);
        sheet.SelectObject(columnId);
        TableProperties = sheet;
    }

    private TablePropertiesViewModel CreateTableDraft(Table table, string? columnId = null)
    {
        var sheet = new TablePropertiesViewModel(_session, table, columnId, () => TableProperties = null,
            () => Workspace.SqlPreviewFormat,
            async (name, sql) => (await _platformService.SaveTextFileAsync("导出单表 SQL", name, "sql", sql)) is not null,
            () => Workspace.EnforceUniqueCodes);
        sheet.SetReuseSources(Workspace.Documents.Where(vm => vm != this && vm.SharedOrigin == SharedOrigin)
            .Select(vm => vm.CurrentDocument));
        return sheet;
    }
}
