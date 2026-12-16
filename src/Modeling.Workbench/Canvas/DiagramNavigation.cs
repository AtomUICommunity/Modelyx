using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Modeling.Workbench.Canvas;

/// <summary>保存一张图纸在当前文档会话中的视角，重访全图时按当时的可见窗口重新适配。</summary>
public sealed class DiagramNavigation : ObservableObject
{
    private readonly DiagramViewHistory _history;
    private DiagramViewport _viewport = DiagramViewport.Initial;
    private Rect? _content;
    private Size _size;

    /// <summary>建立默认按全图比例打开的图纸视图。</summary>
    public DiagramNavigation() : this(false) { }

    /// <summary>建立带默认全图或时序图顶端视角的导航历史。</summary>
    /// <param name="startsAtTop">时序图从顶部显示可阅读的首屏。</param>
    internal DiagramNavigation(bool startsAtTop) =>
        _history = new(new DiagramViewState(DiagramViewport.Initial, true) { StartsAtTop = startsAtTop });

    /// <summary>当前用于绘制和命中测试的图纸坐标变换。</summary>
    public DiagramViewport Viewport
    {
        get => _viewport;
        private set => SetProperty(ref _viewport, value);
    }

    /// <summary>在完成布局后显示图纸。用户手动操作过的图纸恢复原来的缩放和平移。</summary>
    public void Show(Rect? content, Size size)
    {
        _content = content;
        _size = size;
        Apply(_history.Current);
    }

    /// <summary>显式适配当前图纸，包括可能刚刚添加的对象或移动过的折点。</summary>
    public void Fit(Rect? content, Size size)
    {
        _content = content;
        _size = size;
        var fitted = new DiagramViewState(DiagramViewport.Fit(content, size), true);
        _history.Record(fitted);
        Apply(fitted);
    }

    /// <summary>保存一次用户导航。如果在当前边界滚动或只点击抓手，不新增历史记录。</summary>
    public void MoveTo(DiagramViewport viewport, bool mergeWithLast = false)
    {
        if (Viewport == viewport) return;
        _history.Record(new DiagramViewState(viewport, false), mergeWithLast);
        Viewport = viewport;
    }

    /// <summary>通过工作台缩放按钮操作时保持画布中心所指的图纸坐标。</summary>
    public void SetZoom(double zoom) => MoveTo(Viewport.ZoomAt(zoom, new Point(_size.Width / 2, _size.Height / 2)));

    /// <summary>在本张图纸的历史中后退。</summary>
    public void GoBack() => Apply(_history.GoBack());

    /// <summary>在本张图纸的历史中前进。</summary>
    public void GoForward() => Apply(_history.GoForward());

    /// <summary>全图状态按照当前窗口计算，其余历史精确恢复先前的坐标变换。</summary>
    /// <param name="state">需要恢复的初始、全图或手动视图状态。</param>
    private void Apply(DiagramViewState state) =>
        Viewport = !state.FitsToWindow ? state.Viewport
            : state.StartsAtTop ? DiagramViewport.ShowSequenceStart(_content, _size)
            : DiagramViewport.Fit(_content, _size);
}
