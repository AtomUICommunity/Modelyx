namespace Modeling.Workbench.Canvas;

/// <summary>维护同一张图纸的缩放与平移历史，限制会话中的历史占用。</summary>
public sealed class DiagramViewHistory
{
    private const int Capacity = 100;
    private readonly List<DiagramViewState> _states;
    private int _index;

    /// <summary>以图纸初次打开后的视图作为第一条历史。</summary>
    /// <param name="initial">首次打开图纸时应用的状态。</param>
    public DiagramViewHistory(DiagramViewState initial) => _states = [initial];

    /// <summary>获取当前回访位置的视图状态。</summary>
    public DiagramViewState Current => _states[_index];

    /// <summary>获取是否有更早的可回访视图。</summary>
    public bool CanGoBack => _index > 0;

    /// <summary>获取是否有后续的可回访视图。</summary>
    public bool CanGoForward => _index < _states.Count - 1;

    /// <summary>
    /// 保存新的视图，删除回退位置之后的旧分支。同一段滚轮手势可持续更新最后一个状态。
    /// </summary>
    /// <param name="state">操作结束时的视口状态。</param>
    /// <param name="mergeWithLast">新状态与最后一条记录来自同一手势时为 <c>true</c>。</param>
    /// <returns>是否得到可以继续合并到本次手势的末端记录。</returns>
    public bool Record(DiagramViewState state, bool mergeWithLast = false)
    {
        // 同一适配范围随窗口尺寸变化时，只影响下一次回访的计算结果。
        if (Matches(state, Current))
        {
            return mergeWithLast && CanGoBack && !CanGoForward;
        }

        if (mergeWithLast && CanGoBack && !CanGoForward)
        {
            if (Matches(state, _states[_index - 1]))
            {
                _states.RemoveAt(_index);
                _index--;
                return false;
            }
            _states[_index] = state;
            return true;
        }
        if (CanGoForward)
        {
            _states.RemoveRange(_index + 1, _states.Count - _index - 1);
        }
        _states.Add(state);
        if (_states.Count > Capacity)
        {
            _states.RemoveAt(0);
        }
        _index = _states.Count - 1;
        return true;
    }

    /// <summary>检查两个记录是否代表同一个视图，忽略同一适配范围随窗口变化的几何差异。</summary>
    /// <param name="left">第一个状态。</param>
    /// <param name="right">用于比较的状态。</param>
    /// <returns>可以作为同一条视图记录时为 <c>true</c>。</returns>
    private static bool Matches(DiagramViewState left, DiagramViewState right) =>
        left == right || (left.FitsToWindow && right.FitsToWindow && left.PageRegion == right.PageRegion
            && left.StartsAtTop == right.StartsAtTop);

    /// <summary>后退至上一个视图，越过首条记录的请求会保留当前状态。</summary>
    /// <returns>后退后的视图状态。</returns>
    public DiagramViewState GoBack()
    {
        if (CanGoBack)
        {
            _index--;
        }
        return Current;
    }

    /// <summary>前进至下一视图，到达末尾后保留当前状态。</summary>
    /// <returns>前进后的视图状态。</returns>
    public DiagramViewState GoForward()
    {
        if (CanGoForward)
        {
            _index++;
        }
        return Current;
    }
}
