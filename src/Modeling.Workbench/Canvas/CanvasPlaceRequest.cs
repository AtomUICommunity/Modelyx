namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示用户在画布上处于工具放置模式时，点击指定逻辑坐标处请求落放新图元的参数对象。
/// </summary>
public sealed class CanvasPlaceRequest
{
    /// <summary>
    /// 初始化画布点击落放请求参数。
    /// </summary>
    /// <param name="toolMode">当前激活的工具箱放置工具。</param>
    /// <param name="x">画布逻辑横坐标。</param>
    /// <param name="y">画布逻辑纵坐标。</param>
    public CanvasPlaceRequest(CanvasToolMode toolMode, double x, double y)
    {
        ToolMode = toolMode;
        X = x;
        Y = y;
    }

    /// <summary>获取当前工具箱放置模式。</summary>
    public CanvasToolMode ToolMode { get; }

    /// <summary>获取落放点逻辑 X 坐标。</summary>
    public double X { get; }

    /// <summary>获取落放点逻辑 Y 坐标。</summary>
    public double Y { get; }
}
