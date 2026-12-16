namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示业务流程图（BPM）画布背景中的一条水平组织单元泳道渲染快照。
/// </summary>
public sealed class CanvasLaneBand
{
    /// <summary>
    /// 初始化画布泳道渲染快照。
    /// </summary>
    public CanvasLaneBand()
    {
    }

    /// <summary>
    /// 获取或设置泳道稳定标识。
    /// </summary>
    public string LaneId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置泳道显示名称（组织/角色名）。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置泳道左上角 X 坐标。
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// 获取或设置泳道左上角 Y 坐标。
    /// </summary>
    public double Y { get; set; }

    /// <summary>
    /// 获取或设置泳道总宽度。
    /// </summary>
    public double Width { get; set; } = 980;

    /// <summary>
    /// 获取或设置泳道总高度。
    /// </summary>
    public double Height { get; set; } = 156;

    /// <summary>
    /// 获取或设置泳道强调色（十六进制颜色字符串）。
    /// </summary>
    public string AccentColor { get; set; } = "#1677FF";
}
