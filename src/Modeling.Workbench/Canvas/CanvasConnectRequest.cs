namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示用户在画布上使用连线工具从源图元拖拽释放到目标图元时发出的建立关系请求参数。
/// </summary>
public sealed class CanvasConnectRequest
{
    /// <summary>
    /// 初始化画布拖拽连线请求参数。
    /// </summary>
    /// <param name="toolMode">当前激活的连线工具模式。</param>
    /// <param name="sourceSymbolId">拖拽起点图元稳定标识。</param>
    /// <param name="targetSymbolId">拖拽终点图元稳定标识。</param>
    public CanvasConnectRequest(CanvasToolMode toolMode, string sourceSymbolId, string targetSymbolId)
    {
        ToolMode = toolMode;
        SourceSymbolId = sourceSymbolId;
        TargetSymbolId = targetSymbolId;
    }

    /// <summary>获取连线工具模式。</summary>
    public CanvasToolMode ToolMode { get; }

    /// <summary>获取源图元稳定标识。</summary>
    public string SourceSymbolId { get; }

    /// <summary>获取目标图元稳定标识。</summary>
    public string TargetSymbolId { get; }
}
