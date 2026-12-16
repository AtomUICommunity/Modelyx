namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示用户在画布上拖拽八点缩放控点调整图元边界后发出的尺寸更新请求参数。
/// </summary>
public sealed class CanvasResizeRequest
{
    /// <summary>
    /// 初始化画布图元尺寸调整请求参数。
    /// </summary>
    /// <param name="symbolId">图元或批注稳定标识。</param>
    /// <param name="x">调整后左上角 X。</param>
    /// <param name="y">调整后左上角 Y。</param>
    /// <param name="width">调整后宽度。</param>
    /// <param name="height">调整后高度。</param>
    public CanvasResizeRequest(string symbolId, double x, double y, double width, double height)
    {
        SymbolId = symbolId;
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    /// <summary>获取图元稳定标识。</summary>
    public string SymbolId { get; }

    /// <summary>获取新左上角 X 坐标。</summary>
    public double X { get; }

    /// <summary>获取新左上角 Y 坐标。</summary>
    public double Y { get; }

    /// <summary>获取新宽度。</summary>
    public double Width { get; }

    /// <summary>获取新高度。</summary>
    public double Height { get; }
}
