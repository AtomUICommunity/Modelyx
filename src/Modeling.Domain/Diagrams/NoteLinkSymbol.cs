namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示图纸上的批注连接虚线或扩展依赖线（NoteLink / Extended Dependency），可连接任意便签、文件对象与模型图元。
/// </summary>
public sealed class NoteLinkSymbol
{
    /// <summary>
    /// 初始化批注连接线实例。
    /// </summary>
    public NoteLinkSymbol()
    {
    }

    /// <summary>获取或设置批注连线的全局稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置起点符号或批注的稳定标识。</summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>获取或设置终点符号或批注的稳定标识。</summary>
    public string TargetId { get; set; } = string.Empty;

    /// <summary>获取或设置可选连线标签。</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前批注连线的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public NoteLinkSymbol Clone()
    {
        return new NoteLinkSymbol
        {
            Id = Id,
            SourceId = SourceId,
            TargetId = TargetId,
            Label = Label
        };
    }
}
