namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示用户在 ER 图纸画布中完成一次表符号拖拽并松开指针后的最终位置事件参数。
/// </summary>
public sealed class SymbolMovedEventArgs : EventArgs
{
    /// <summary>
    /// 使用目标符号标识与最终画布坐标初始化事件参数。
    /// </summary>
    /// <param name="symbolId">被拖拽的表图形符号稳定标识。</param>
    /// <param name="newX">拖拽结束后的画布 X 坐标。</param>
    /// <param name="newY">拖拽结束后的画布 Y 坐标。</param>
    public SymbolMovedEventArgs(string symbolId, double newX, double newY)
    {
        SymbolId = symbolId;
        NewX = newX;
        NewY = newY;
    }

    /// <summary>
    /// 获取被移动的表图形符号稳定标识。
    /// </summary>
    public string SymbolId { get; }

    /// <summary>
    /// 获取拖拽结束时的水平画布坐标（逻辑像素）。
    /// </summary>
    public double NewX { get; }

    /// <summary>
    /// 获取拖拽结束时的垂直画布坐标（逻辑像素）。
    /// </summary>
    public double NewY { get; }
}
