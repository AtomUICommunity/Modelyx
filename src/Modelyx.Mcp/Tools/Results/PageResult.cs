namespace Modelyx.Mcp.Tools.Results;

/// <summary>使用零起点偏移量的一页工具结果。</summary>
/// <typeparam name="T">业务结果条目的类型。</typeparam>
/// <param name="Items">当前页包含的条目。</param>
/// <param name="Total">完整结果集的条目数量。</param>
/// <param name="NextOffset">下一页的起点。到达末页时为空。</param>
internal sealed record PageResult<T>(IReadOnlyList<T> Items, int Total, int? NextOffset);
