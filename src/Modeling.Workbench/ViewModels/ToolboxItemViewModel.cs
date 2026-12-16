using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Workbench.Canvas;

namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示 右侧可折叠工具箱（Toolbox）中的单个可切换工具按钮模型。
/// </summary>
public sealed partial class ToolboxItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isActive;

    /// <summary>
    /// 初始化工具箱条目视图模型。
    /// </summary>
    /// <param name="toolMode">绑定的画布交互工具模式。</param>
    /// <param name="title">工具简短中文名称。</param>
    /// <param name="tooltip">鼠标悬停提示（包含操作说明与快捷键）。</param>
    /// <param name="iconPathData">SVG 矢量图标路径数据（24x24 坐标系）。</param>
    /// <param name="accentColor">图标高亮语义色。</param>
    public ToolboxItemViewModel(
        CanvasToolMode toolMode,
        string title,
        string tooltip,
        string iconPathData,
        string accentColor = "#1677FF")
    {
        ToolMode = toolMode;
        Title = title;
        Tooltip = tooltip;
        IconPathData = iconPathData;
        AccentColor = accentColor;
    }

    /// <summary>获取此工具按钮对应的画布工具模式。</summary>
    public CanvasToolMode ToolMode { get; }

    /// <summary>获取工具显示名称（用于列表模式与提示）。</summary>
    public string Title { get; }

    /// <summary>获取完整悬停提示说明。</summary>
    public string Tooltip { get; }

    /// <summary>获取 24x24 视口下的 SVG 矢量图标路径字符串。</summary>
    public string IconPathData { get; }

    /// <summary>获取工具强调色十六进制值。</summary>
    public string AccentColor { get; }

    /// <summary>获取当前激活态的背景高亮色（网格与列表模式统一呈现源文件蓝色选中框效果）。</summary>
    public string ActiveBackground => IsActive ? "#E6F4FF" : "Transparent";

    /// <summary>获取当前激活态的边框高亮色。</summary>
    public string ActiveBorderColor => IsActive ? "#1677FF" : "Transparent";

    /// <summary>
    /// 当 <see cref="IsActive"/> 切换时联动刷新高亮背景与边框通知。
    /// </summary>
    /// <param name="value">最新激活状态。</param>
    partial void OnIsActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(ActiveBackground));
        OnPropertyChanged(nameof(ActiveBorderColor));
    }
}
