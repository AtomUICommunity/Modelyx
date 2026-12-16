namespace Modeling.Workbench.Canvas;

/// <summary>表示要打印的连续页码或手动选中的各页。</summary>
/// <param name="From">连续范围的起始页码。</param>
/// <param name="To">连续范围的终止页码。</param>
/// <param name="Pages">手动勾选的页码。为空时使用连续范围。</param>
public sealed record DiagramPrintSelection(int From, int To, IReadOnlySet<int>? Pages = null)
{
    /// <summary>获取待打印的实际页数。</summary>
    public int Count => Pages?.Count ?? Math.Max(0, To - From + 1);

    /// <summary>检查页码是否属于当前打印范围。</summary>
    /// <param name="page">从 1 开始的页码。</param>
    /// <returns>选中的页返回 <c>true</c>。</returns>
    public bool Includes(int page) => Pages?.Contains(page) ?? page >= From && page <= To;

    /// <summary>按原始页码的升序返回所有待输出页。</summary>
    /// <returns>连续或手动勾选的页码。</returns>
    public IEnumerable<int> EnumeratePages() => Pages is null ? Enumerable.Range(From, Count) : Pages.Order();
}
