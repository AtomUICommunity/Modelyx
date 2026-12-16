namespace Modeling.Application.Analysis;

/// <summary>
/// 表示跨模型影响分析结果中的单条上下游受影响对象记录。
/// </summary>
public sealed class ImpactAnalysisItem
{
    /// <summary>
    /// 初始化影响分析条目。
    /// </summary>
    public ImpactAnalysisItem()
    {
    }

    /// <summary>
    /// 获取或设置关联方向标签（例如“上游来源”、“下游派生”、“直接引用”、“流程关联”、“图纸符号”）。
    /// </summary>
    public string Direction { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置对象所属模型类别（例如 <c>CDM</c>、<c>LDM</c>、<c>PDM</c>、<c>BPM</c>、<c>OOM</c>、<c>Diagram</c>）。
    /// </summary>
    public string ModelLayer { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置受影响对象的稳定标识。
    /// </summary>
    public string ObjectId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置受影响对象标题。
    /// </summary>
    public string ObjectTitle { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置具体依赖关系说明。
    /// </summary>
    public string RelationDetail { get; set; } = string.Empty;
}
