namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示用户在画布上框选多个图元并整体拖动释放后发出的批量坐标更新请求参数。
/// </summary>
public sealed class CanvasMultiMoveRequest
{
    /// <summary>
    /// 初始化画布多图元批量移动请求参数。
    /// </summary>
    /// <param name="positions">每个被移动图元标识对应的新逻辑坐标字典。</param>
    public CanvasMultiMoveRequest(IReadOnlyDictionary<string, (double X, double Y)> positions)
    {
        Positions = positions;
    }

    /// <summary>获取图元标识到新逻辑坐标 <c>(X, Y)</c> 的映射字典。</summary>
    public IReadOnlyDictionary<string, (double X, double Y)> Positions { get; }
}
