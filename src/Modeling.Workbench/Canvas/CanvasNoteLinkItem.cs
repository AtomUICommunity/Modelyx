namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示提交给画布控件渲染的批注虚线连接线（NoteLink）投影对象。
/// </summary>
public sealed class CanvasNoteLinkItem
{
    /// <summary>
    /// 初始化画布批注连线渲染项。
    /// </summary>
    public CanvasNoteLinkItem()
    {
    }

    /// <summary>当前批注连线是否已被画布选中。</summary>
    public bool IsSelected { get; set; }

    /// <summary>获取或设置批注连线稳定标识。</summary>
    public string LinkId { get; set; } = string.Empty;

    /// <summary>获取或设置起点符号或批注标识。</summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>获取或设置终点符号或批注标识。</summary>
    public string TargetId { get; set; } = string.Empty;

    /// <summary>获取或设置连线中点可选标注文本。</summary>
    public string Label { get; set; } = string.Empty;
}
