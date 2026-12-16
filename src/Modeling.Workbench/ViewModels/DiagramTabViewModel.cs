namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示工作台中央图纸切换栏中的单张图纸页签项。
/// </summary>
public sealed class DiagramTabViewModel
{
    /// <summary>
    /// 初始化图纸页签视图项。
    /// </summary>
    public DiagramTabViewModel()
    {
    }

    /// <summary>
    /// 获取或设置图纸稳定标识。
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置图纸显示名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置图纸上摆放的表符号计数文本。
    /// </summary>
    public string SymbolCountText { get; set; } = string.Empty;

    /// <summary>
    /// 返回用于在下拉选择或页签列表展示的友好字符串。
    /// </summary>
    /// <returns>包含图纸名称与表数量的字符串。</returns>
    public override string ToString()
    {
        return $"{Name} ({SymbolCountText})";
    }
}
