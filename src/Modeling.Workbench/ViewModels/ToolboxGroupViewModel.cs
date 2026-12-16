using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示 右侧工具箱中的一个可折叠分组（例如 Standard、Physical Diagram、Free Symbols、Predefined Symbols）。
/// </summary>
public sealed partial class ToolboxGroupViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isExpanded = true;

    /// <summary>
    /// 初始化工具箱分组视图模型。
    /// </summary>
    /// <param name="groupTitle">分组标题。</param>
    /// <param name="isExpanded">是否默认展开。</param>
    /// <param name="items">分组内的工具按钮集合。</param>
    public ToolboxGroupViewModel(string groupTitle, bool isExpanded, IEnumerable<ToolboxItemViewModel> items)
    {
        GroupTitle = groupTitle;
        _isExpanded = isExpanded;
        Items = new ObservableCollection<ToolboxItemViewModel>(items);
    }

    /// <summary>获取分组标题名称。</summary>
    public string GroupTitle { get; }

    /// <summary>获取分组下属的工具按钮集合。</summary>
    public ObservableCollection<ToolboxItemViewModel> Items { get; }
}
