using ModelContextProtocol;
using Modelyx.Mcp.Tools.Results;

namespace Modelyx.Mcp.Tools;

/// <summary>构造使用零起点偏移量的工具分页响应。</summary>
internal static class ToolPage
{
    /// <summary>返回指定范围内的数据及下一页偏移量。</summary>
    /// <param name="items">已按调用方业务规则排序的结果集。</param>
    /// <param name="offset">从零开始的条目偏移量。</param>
    /// <param name="limit">单页条目数量，取值范围为 1 至 100。</param>
    /// <typeparam name="T">返回条目的数据类型。</typeparam>
    /// <returns>当前页、匹配总数以及可空的下一页偏移量。</returns>
    public static PageResult<T> Create<T>(IReadOnlyList<T> items, int offset, int limit)
    {
        if (offset < 0 || limit is < 1 or > 100)
        {
            throw new McpException("offset 必须大于等于 0，limit 必须在 1 至 100 之间。");
        }

        T[] page = items.Skip(offset).Take(limit).ToArray();
        return new PageResult<T>(page, items.Count, page.Length < items.Count - offset ? offset + page.Length : null);
    }
}
