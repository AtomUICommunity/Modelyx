using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Modeling.Domain.Diagrams;
using Modeling.Workbench.Themes;

namespace Modeling.Workbench.Canvas;

/// <summary>
/// 跨平台全模型高 DPI 交互式建模图纸画布控件，原生支持渲染与拖拽交互：
/// PDM 物理表与视图、CDM 概念实体与 M:N/继承、LDM 逻辑 ER、BPM 多泳道流程图（开始/结束/流程/子流程/决策菱形/资源圆柱）、
/// OOM 三段式 UML 类图（继承/实现/聚合/组合/依赖）及 PRJ 多模型项目依赖图。
/// </summary>
public sealed partial class DiagramCanvasControl : Control
{
    private const double HeaderHeight = 46;
    private const double RowHeight = 23;
    private const double GridSpacing = 24;

    /// <summary>画布右键或键盘菜单所指的符号，空白处不继承上一次命中。</summary>
    public static readonly StyledProperty<string?> ContextSymbolIdProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, string?>(nameof(ContextSymbolId));

    /// <summary>传给右键属性命令的确切对象。</summary>
    public string? ContextSymbolId
    {
        get => GetValue(ContextSymbolIdProperty);
        private set => SetValue(ContextSymbolIdProperty, value);
    }

    /// <summary>
    /// 定义 PDM 物理表节点集合的依赖属性。
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<CanvasTableNode>?> NodesProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, IReadOnlyList<CanvasTableNode>?>(nameof(Nodes));

    /// <summary>
    /// 定义 PDM 外键连线集合的依赖属性。
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<CanvasForeignKeyEdge>?> EdgesProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, IReadOnlyList<CanvasForeignKeyEdge>?>(nameof(Edges));

    /// <summary>
    /// 定义 BPM 组织泳道背景集合的依赖属性。
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<CanvasLaneBand>?> LanesProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, IReadOnlyList<CanvasLaneBand>?>(nameof(Lanes));

    /// <summary>
    /// 定义通用多模型图形节点集合（CDM/LDM/View/BPM/OOM/PRJ）的依赖属性。
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<CanvasShapeNode>?> ShapeNodesProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, IReadOnlyList<CanvasShapeNode>?>(nameof(ShapeNodes));

    /// <summary>
    /// 定义通用多模型连线集合（CDM/LDM/BPM/OOM/PRJ）的依赖属性。
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<CanvasGenericEdge>?> GenericEdgesProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, IReadOnlyList<CanvasGenericEdge>?>(nameof(GenericEdges));

    /// <summary>
    /// 定义画布当前缩放倍率的依赖属性，支持大型图纸的全图缩放。
    /// </summary>
    public static readonly StyledProperty<double> ZoomLevelProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, double>(nameof(ZoomLevel), 1.0);

    /// <summary>
    /// 定义画布是否使用暗色主题配色的依赖属性。
    /// </summary>
    public static readonly StyledProperty<bool> IsDarkThemeProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, bool>(nameof(IsDarkTheme), false);

    /// <summary>
    /// 定义画布当前主题语义色板的依赖属性，驱动网格形态、圆角精度与表卡片配色。
    /// </summary>
    public static readonly StyledProperty<WorkbenchThemePalette?> ThemePaletteProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, WorkbenchThemePalette?>(nameof(ThemePalette));

    /// <summary>
    /// 定义画布右上角工程标题框（CAD Title Block）文字的依赖属性。
    /// </summary>
    public static readonly StyledProperty<string?> CanvasTitleBlockProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, string?>(nameof(CanvasTitleBlock));

    /// <summary>
    /// 定义单击选中任意表符号或通用图形节点符号时执行的 MVVM 命令属性（参数为符号稳定标识）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> SelectSymbolCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(SelectSymbolCommand));

    /// <summary>
    /// 定义单击选中外键或通用连线时执行的 MVVM 命令属性（参数为关系稳定标识）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> SelectForeignKeyCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(SelectForeignKeyCommand));

    /// <summary>
    /// 定义表符号或通用图形节点拖拽结束并提交位置变更时执行的 MVVM 命令属性（参数为 <see cref="SymbolMovedEventArgs"/>）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> MoveSymbolCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(MoveSymbolCommand));

    /// <summary>
    /// 定义当前激活的 工具箱交互模式依赖属性。
    /// </summary>
    public static readonly StyledProperty<CanvasToolMode> ActiveToolProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, CanvasToolMode>(nameof(ActiveTool), CanvasToolMode.Pointer);

    /// <summary>
    /// 定义自由符号与批注集合的依赖属性（Note、TitleBlock、PackageBox、Area、矢量图形等）。
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<CanvasAnnotationItem>?> AnnotationsProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, IReadOnlyList<CanvasAnnotationItem>?>(nameof(Annotations));

    /// <summary>
    /// 定义批注连接虚线集合（NoteLink）的依赖属性。
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<CanvasNoteLinkItem>?> NoteLinksProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, IReadOnlyList<CanvasNoteLinkItem>?>(nameof(NoteLinks));

    /// <summary>
    /// 定义在放置模式下点击画布精确坐标落放图元时执行的 MVVM 命令属性（参数为 <see cref="CanvasPlaceRequest"/>）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> PlaceToolCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(PlaceToolCommand));

    /// <summary>
    /// 定义在连线模式下从一个图元拖拽释放到另一图元时执行的 MVVM 命令属性（参数为 <see cref="CanvasConnectRequest"/>）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> ConnectSymbolsCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(ConnectSymbolsCommand));

    /// <summary>
    /// 定义拖拽八点缩放控点调整图元尺寸时执行的 MVVM 命令属性（参数为 <see cref="CanvasResizeRequest"/>）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> ResizeSymbolCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(ResizeSymbolCommand));

    /// <summary>
    /// 定义框选并整体拖动多个图元或批注后提交批量坐标的 MVVM 命令属性（参数为 <see cref="CanvasMultiMoveRequest"/>）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> MultiMoveSymbolsCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(MultiMoveSymbolsCommand));

    /// <summary>
    /// 定义使用剪刀工具点击或按 Delete 键删除图元/连线时执行的 MVVM 命令属性（参数为目标稳定标识）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> DeleteSymbolCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(DeleteSymbolCommand));

    /// <summary>
    /// 定义双击图元或使用属性探针点击图元时执行的 MVVM 命令属性（参数为图元稳定标识）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> DoubleClickSymbolCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(DoubleClickSymbolCommand));

    /// <summary>
    /// 定义右键或 Esc 退出放置/连线模式并切回指针工具时执行的 MVVM 命令属性。
    /// </summary>
    public static readonly StyledProperty<ICommand?> ResetToPointerCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(ResetToPointerCommand));

    /// <summary>
    /// 定义画布多选集合变化时同步给 ViewModel 的 MVVM 命令属性（参数为选中符号 ID 列表，用于对齐分布工具栏）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> MultiSelectChangedCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(MultiSelectChangedCommand));

    /// <summary>
    /// 定义图纸显示偏好（Display Preferences）的依赖属性（控制网格、分页线、鹰眼、Name/Code 与连线路由）。
    /// </summary>
    public static readonly StyledProperty<DiagramDisplayPreferences?> DisplayPreferencesProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, DiagramDisplayPreferences?>(nameof(DisplayPreferences));

    /// <summary>
    /// 定义拖拽或删除外键连线转折点后提交新路径的 MVVM 命令属性（参数为 <see cref="CanvasBendPointRequest"/>）。
    /// </summary>
    public static readonly StyledProperty<ICommand?> UpdateEdgeBendPointsCommandProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, ICommand?>(nameof(UpdateEdgeBendPointsCommand));

    /// <summary>
    /// 定义用于由工具栏触发视图导航动作的命令令牌（格式如 <c>FitAll:1</c>、<c>ActualSize:2</c>、<c>Back:3</c>、<c>Forward:4</c>）。
    /// </summary>
    public static readonly StyledProperty<string?> ViewportActionTokenProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, string?>(nameof(ViewportActionToken));

    /// <summary>当前文档中这张图纸所拥有的视图和导航历史。</summary>
    public static readonly StyledProperty<DiagramNavigation?> NavigationProperty =
        AvaloniaProperty.Register<DiagramCanvasControl, DiagramNavigation?>(nameof(Navigation));

    /// <summary>获取或设置绑定到当前图纸的视角。</summary>
    public DiagramNavigation? Navigation
    {
        get => GetValue(NavigationProperty);
        set => SetValue(NavigationProperty, value);
    }

    private double _panX = 16;
    private double _panY = 16;
    private bool _isPanning;
    private bool _isSpacePanning;
    private Point _panPointerStartScreen;
    private double _panOriginX;
    private double _panOriginY;

    private readonly DiagramNavigation _standaloneNavigation = new();
    private DiagramNavigation CurrentNavigation => Navigation ?? _standaloneNavigation;
    private bool _restoreDiagram = true;
    private Size _lastViewportSize;
    private long _lastWheelTick;

    // 外键连线转折点拖拽状态
    private CanvasForeignKeyEdge? _draggingBendEdge;
    private int _draggingBendIndex = -1;
    private List<DiagramPoint>? _draggingBendPoints;
    private IPointer? _bendPointer;

    // 缩略图鹰眼交互矩形
    private Rect _minimapScreenRect;
    private Rect _minimapWorldBounds;
    private bool _isMinimapDragging;

    // 多图元/单图元拖拽状态与对齐参考线
    private bool _isDraggingSelection;
    private Point _dragPointerStartWorld;
    private readonly Dictionary<string, (double X, double Y)> _dragOrigins = new(StringComparer.Ordinal);
    private readonly HashSet<string> _multiSelectedIds = new(StringComparer.Ordinal);
    private double? _snapGuideX;
    private double? _snapGuideY;

    // 八点缩放控点状态
    private string? _resizingSymbolId;
    private int _resizeHandleIndex = -1;
    private Rect _resizeOriginalRect;

    // 框选与框选缩放状态
    private bool _isMarqueeSelecting;
    private bool _isZoomBoxing;
    private Point _boxStartWorld;
    private Point _boxCurrentWorld;

    // 拖拽橡皮筋连线状态
    private string? _connectSourceId;
    private Point _connectSourceAnchorWorld;
    private Point _connectCurrentWorld;
    private string? _connectHoverTargetId;

    // 指针悬停高亮状态（用于悬停光晕与关联外键联动高亮）
    private string? _hoveredSymbolId;

    /// <summary>获取当前生效的画布主题色板（优先使用显式绑定的 ThemePalette）。</summary>
    private WorkbenchThemePalette EffectivePalette =>
        ThemePalette ?? (IsDarkTheme ? WorkbenchThemeCatalog.ObsidianDark : WorkbenchThemeCatalog.ClassicCad);

    /// <summary>
    /// 静态构造函数：注册影响重绘的依赖属性变更通知与工具光标联动。
    /// </summary>
    static DiagramCanvasControl()
    {
        AffectsRender<DiagramCanvasControl>(
            NodesProperty,
            EdgesProperty,
            LanesProperty,
            ShapeNodesProperty,
            SequenceFramesProperty,
            GenericEdgesProperty,
            AnnotationsProperty,
            NoteLinksProperty,
            ActiveToolProperty,
            DisplayPreferencesProperty,
            ZoomLevelProperty,
            IsDarkThemeProperty,
            ThemePaletteProperty,
            CanvasTitleBlockProperty);

        ActiveToolProperty.Changed.AddClassHandler<DiagramCanvasControl>((canvas, _) => canvas.UpdateCursorForActiveTool());
        NavigationProperty.Changed.AddClassHandler<DiagramCanvasControl>((canvas, args) =>
            canvas.ChangeNavigation(args.OldValue as DiagramNavigation, args.NewValue as DiagramNavigation));
        ViewportActionTokenProperty.Changed.AddClassHandler<DiagramCanvasControl>((canvas, args) =>
        {
            if (args.NewValue is string token && !string.IsNullOrWhiteSpace(token))
            {
                canvas.ExecuteViewportActionToken(token);
            }
        });
    }

    /// <summary>
    /// 初始化全模型交互式画布控件。
    /// </summary>
    public DiagramCanvasControl()
    {
        ClipToBounds = true;
        Focusable = true;
        _standaloneNavigation.PropertyChanged += NavigationChanged;
    }

    /// <summary>换图时解除旧视角的通知，延至布局时使用新图纸全部投影和实际画布尺寸。</summary>
    private void ChangeNavigation(DiagramNavigation? previous, DiagramNavigation? current)
    {
        (previous ?? _standaloneNavigation).PropertyChanged -= NavigationChanged;
        (current ?? _standaloneNavigation).PropertyChanged += NavigationChanged;
        CancelActiveInteractiveGestures(restorePreview: false);
        _isMinimapDragging = false;
        _isSpacePanning = false;
        _multiSelectedIds.Clear();
        _hoveredSymbolId = null;
        ContextSymbolId = null;
        _lastWheelTick = 0;
        _restoreDiagram = true;
        InvalidateArrange();
        InvalidateVisual();
    }

    /// <summary>新图纸首开全图，回访恢复原视角。编辑期间正常刷新投影时维持当前坐标变换。</summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        Size size = base.ArrangeOverride(finalSize);
        if (size.Width > 0 && size.Height > 0 && (_restoreDiagram || size != _lastViewportSize))
        {
            bool changedDiagram = _restoreDiagram;
            _restoreDiagram = false;
            _lastViewportSize = size;
            if (changedDiagram) NotifyMultiSelectChanged();
            CurrentNavigation.Show(ComputeAllContentBounds(), size);
            ApplyNavigationViewport();
        }
        return size;
    }

    /// <summary>从工作台工具栏或视图历史应用一次新的图纸坐标变换。</summary>
    private void NavigationChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
        ApplyNavigationViewport();

    /// <summary>同步渲染比例与屏幕平移，使命中测试和缩略图使用相同的变换。</summary>
    private void ApplyNavigationViewport()
    {
        DiagramViewport view = CurrentNavigation.Viewport;
        SetCurrentValue(ZoomLevelProperty, view.Zoom);
        _panX = view.Offset.X;
        _panY = view.Offset.Y;
        InvalidateVisual();
    }

    /// <summary>
    /// 获取或设置 PDM 物理表节点集合。
    /// </summary>
    public IReadOnlyList<CanvasTableNode>? Nodes
    {
        get => GetValue(NodesProperty);
        set => SetValue(NodesProperty, value);
    }

    /// <summary>
    /// 获取或设置 PDM 外键连线集合。
    /// </summary>
    public IReadOnlyList<CanvasForeignKeyEdge>? Edges
    {
        get => GetValue(EdgesProperty);
        set => SetValue(EdgesProperty, value);
    }

    /// <summary>
    /// 获取或设置 BPM 泳道背景集合。
    /// </summary>
    public IReadOnlyList<CanvasLaneBand>? Lanes
    {
        get => GetValue(LanesProperty);
        set => SetValue(LanesProperty, value);
    }

    /// <summary>
    /// 获取或设置通用多模型图形节点集合。
    /// </summary>
    public IReadOnlyList<CanvasShapeNode>? ShapeNodes
    {
        get => GetValue(ShapeNodesProperty);
        set => SetValue(ShapeNodesProperty, value);
    }

    /// <summary>
    /// 获取或设置通用多模型连线集合。
    /// </summary>
    public IReadOnlyList<CanvasGenericEdge>? GenericEdges
    {
        get => GetValue(GenericEdgesProperty);
        set => SetValue(GenericEdgesProperty, value);
    }

    /// <summary>
    /// 获取或设置当前画布缩放倍率。
    /// </summary>
    public double ZoomLevel
    {
        get => GetValue(ZoomLevelProperty);
        set => SetValue(ZoomLevelProperty, DiagramViewport.NormalizeZoom(value));
    }

    /// <summary>
    /// 获取或设置是否启用暗色画布配色。
    /// </summary>
    public bool IsDarkTheme
    {
        get => GetValue(IsDarkThemeProperty);
        set => SetValue(IsDarkThemeProperty, value);
    }

    /// <summary>
    /// 获取或设置当前画布绑定的完整主题语义色板。
    /// </summary>
    public WorkbenchThemePalette? ThemePalette
    {
        get => GetValue(ThemePaletteProperty);
        set => SetValue(ThemePaletteProperty, value);
    }

    /// <summary>
    /// 获取或设置画布右上角工程标题框文字（如模型名、DBMS 与对象计数）。
    /// </summary>
    public string? CanvasTitleBlock
    {
        get => GetValue(CanvasTitleBlockProperty);
        set => SetValue(CanvasTitleBlockProperty, value);
    }

    /// <summary>
    /// 获取或设置选中任意节点符号时触发的 MVVM 命令。
    /// </summary>
    public ICommand? SelectSymbolCommand
    {
        get => GetValue(SelectSymbolCommandProperty);
        set => SetValue(SelectSymbolCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置选中连线时触发的 MVVM 命令。
    /// </summary>
    public ICommand? SelectForeignKeyCommand
    {
        get => GetValue(SelectForeignKeyCommandProperty);
        set => SetValue(SelectForeignKeyCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置拖拽节点释放后提交最终坐标的 MVVM 命令。
    /// </summary>
    public ICommand? MoveSymbolCommand
    {
        get => GetValue(MoveSymbolCommandProperty);
        set => SetValue(MoveSymbolCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置当前激活的 工具箱交互模式。
    /// </summary>
    public CanvasToolMode ActiveTool
    {
        get => GetValue(ActiveToolProperty);
        set => SetValue(ActiveToolProperty, value);
    }

    /// <summary>
    /// 获取或设置自由符号与批注集合。
    /// </summary>
    public IReadOnlyList<CanvasAnnotationItem>? Annotations
    {
        get => GetValue(AnnotationsProperty);
        set => SetValue(AnnotationsProperty, value);
    }

    /// <summary>
    /// 获取或设置批注虚线连接线集合。
    /// </summary>
    public IReadOnlyList<CanvasNoteLinkItem>? NoteLinks
    {
        get => GetValue(NoteLinksProperty);
        set => SetValue(NoteLinksProperty, value);
    }

    /// <summary>
    /// 获取或设置点击放置图元命令。
    /// </summary>
    public ICommand? PlaceToolCommand
    {
        get => GetValue(PlaceToolCommandProperty);
        set => SetValue(PlaceToolCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置拖拽连线命令。
    /// </summary>
    public ICommand? ConnectSymbolsCommand
    {
        get => GetValue(ConnectSymbolsCommandProperty);
        set => SetValue(ConnectSymbolsCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置八点控点缩放命令。
    /// </summary>
    public ICommand? ResizeSymbolCommand
    {
        get => GetValue(ResizeSymbolCommandProperty);
        set => SetValue(ResizeSymbolCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置多图元批量移动命令。
    /// </summary>
    public ICommand? MultiMoveSymbolsCommand
    {
        get => GetValue(MultiMoveSymbolsCommandProperty);
        set => SetValue(MultiMoveSymbolsCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置删除图元/连线命令。
    /// </summary>
    public ICommand? DeleteSymbolCommand
    {
        get => GetValue(DeleteSymbolCommandProperty);
        set => SetValue(DeleteSymbolCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置双击打开属性面板命令。
    /// </summary>
    public ICommand? DoubleClickSymbolCommand
    {
        get => GetValue(DoubleClickSymbolCommandProperty);
        set => SetValue(DoubleClickSymbolCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置复位至指针工具命令。
    /// </summary>
    public ICommand? ResetToPointerCommand
    {
        get => GetValue(ResetToPointerCommandProperty);
        set => SetValue(ResetToPointerCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置多选集合变更通知命令。
    /// </summary>
    public ICommand? MultiSelectChangedCommand
    {
        get => GetValue(MultiSelectChangedCommandProperty);
        set => SetValue(MultiSelectChangedCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置图纸显示偏好配置。
    /// </summary>
    public DiagramDisplayPreferences? DisplayPreferences
    {
        get => GetValue(DisplayPreferencesProperty);
        set => SetValue(DisplayPreferencesProperty, value);
    }

    /// <summary>
    /// 获取或设置连线转折点拖拽更新命令。
    /// </summary>
    public ICommand? UpdateEdgeBendPointsCommand
    {
        get => GetValue(UpdateEdgeBendPointsCommandProperty);
        set => SetValue(UpdateEdgeBendPointsCommandProperty, value);
    }

    /// <summary>
    /// 获取或设置视图导航动作令牌。
    /// </summary>
    public string? ViewportActionToken
    {
        get => GetValue(ViewportActionTokenProperty);
        set => SetValue(ViewportActionTokenProperty, value);
    }

    /// <summary>
    /// 测量给定表节点与外键连线集合的总外包矩形，供分页打印预览与 PDF 导出计算页面网格。
    /// </summary>
    /// <param name="nodes">表节点快照集合。</param>
    /// <param name="edges">外键连线快照集合。</param>
    /// <param name="selectedOnly">是否仅测量处于选中状态的符号。</param>
    /// <returns>合并后的世界坐标外包矩形；无有效符号时返回 <c>null</c>。</returns>
    internal static Rect? MeasureSymbols(
        IReadOnlyList<CanvasTableNode> nodes,
        IReadOnlyList<CanvasForeignKeyEdge> edges,
        bool selectedOnly, IReadOnlyList<CanvasShapeNode>? shapes = null, IReadOnlyList<CanvasGenericEdge>? genericEdges = null,
        DiagramDisplayPreferences? preferences = null, IReadOnlyList<DiagramSequenceFrame>? sequenceFrames = null)
    {
        Rect? union = null;
        HashSet<string> includedIds = new(StringComparer.Ordinal);
        var rects = new Dictionary<string, Rect>(StringComparer.Ordinal);
        void Include(Rect r) => union = union?.Union(r) ?? r;

        foreach (CanvasTableNode node in nodes)
        {
            rects[node.SymbolId] = ComputeTableRect(node);
            if (selectedOnly && !node.IsSelected)
            {
                continue;
            }

            includedIds.Add(node.SymbolId);
            Include(rects[node.SymbolId]);
        }
        foreach (var shape in shapes ?? [])
        {
            rects[shape.SymbolId] = ComputeShapeRect(shape);
            if (selectedOnly && !shape.IsSelected) continue;
            includedIds.Add(shape.SymbolId);
            Include(MeasureSequenceLifeline(shape, rects[shape.SymbolId]));
        }
        if (!selectedOnly)
            foreach (var frame in sequenceFrames ?? []) Include(new Rect(frame.X, frame.Y, frame.Width, frame.Height));

        var entities = EntityBounds(nodes, shapes, selectedOnly: selectedOnly);
        foreach (CanvasForeignKeyEdge edge in edges)
        {
            if (selectedOnly && !edge.IsSelected
                && (!includedIds.Contains(edge.SourceSymbolId) || !includedIds.Contains(edge.TargetSymbolId)))
            {
                continue;
            }

            if (rects.TryGetValue(edge.SourceSymbolId, out var sr) && rects.TryGetValue(edge.TargetSymbolId, out var tr))
                foreach (var pt in GetEdgePath(edge, sr, tr, edge.BendPoints, preferences, entities)) Include(new Rect(pt, new Size(1, 1)));
        }
        foreach (var edge in genericEdges ?? [])
        {
            if (selectedOnly && !edge.IsSelected && !(includedIds.Contains(edge.SourceSymbolId) && includedIds.Contains(edge.TargetSymbolId))) continue;
            if (rects.TryGetValue(edge.SourceSymbolId, out var sr) && rects.TryGetValue(edge.TargetSymbolId, out var tr))
                foreach (var pt in GetGenericEdgePath(edge, sr, tr, preferences, entities)) Include(new Rect(pt, new Size(1, 1)));
        }

        return union;
    }

    /// <summary>
    /// 按打印或预览模式绘制一组物理表节点与外键连线，供打印预览控件和 PDF 导出器复用。
    /// </summary>
    /// <param name="context">目标绘图上下文。</param>
    /// <param name="nodes">表节点快照列表。</param>
    /// <param name="edges">外键连线快照列表。</param>
    /// <param name="nodeMap">按符号标识索引的表节点字典。</param>
    /// <param name="dark">是否暗色模式。</param>
    /// <param name="printing">是否处于打印输出模式（隐藏选中蓝框光晕）。</param>
    /// <param name="selectedOnly">是否仅绘制已选中符号。</param>
    /// <param name="monochrome">是否采用黑白高对比打印配色。</param>
    internal static void DrawSymbols(
        DrawingContext context,
        IReadOnlyList<CanvasTableNode> nodes,
        IReadOnlyList<CanvasForeignKeyEdge> edges,
        Dictionary<string, CanvasTableNode> nodeMap,
        bool dark,
        bool printing = false,
        bool selectedOnly = false,
        bool monochrome = false,
        DiagramDisplayPreferences? preferences = null,
        IReadOnlyList<CanvasShapeNode>? shapes = null, IReadOnlyList<CanvasGenericEdge>? genericEdges = null,
        IReadOnlyList<DiagramSequenceFrame>? sequenceFrames = null)
    {
        if (!selectedOnly) DrawSequenceFrames(context, sequenceFrames ?? [], dark, monochrome);
        HashSet<string> included = new(StringComparer.Ordinal);
        foreach (CanvasTableNode n in nodes)
        {
            if (!selectedOnly || n.IsSelected)
            {
                included.Add(n.SymbolId);
            }
        }

        var shapeRects = new Dictionary<string, Rect>(StringComparer.Ordinal);
        foreach (var shape in shapes ?? [])
        {
            shapeRects[shape.SymbolId] = ComputeShapeRect(shape);
            if (!selectedOnly || shape.IsSelected) included.Add(shape.SymbolId);
        }
        var entities = EntityBounds(nodes, shapes, selectedOnly: selectedOnly);
        foreach (var edge in genericEdges ?? [])
        {
            if (selectedOnly && !edge.IsSelected && !(included.Contains(edge.SourceSymbolId) && included.Contains(edge.TargetSymbolId))) continue;
            if (shapeRects.TryGetValue(edge.SourceSymbolId, out var sr) && shapeRects.TryGetValue(edge.TargetSymbolId, out var tr))
                DrawGenericEdge(context, edge, sr, tr, dark, preferences ?? new(), entities, printing, monochrome);
        }
        foreach (CanvasForeignKeyEdge edge in edges)
        {
            if (selectedOnly && !edge.IsSelected
                && (!included.Contains(edge.SourceSymbolId) || !included.Contains(edge.TargetSymbolId)))
            {
                continue;
            }

            if (nodeMap.TryGetValue(edge.SourceSymbolId, out CanvasTableNode? src)
                && nodeMap.TryGetValue(edge.TargetSymbolId, out CanvasTableNode? tgt))
            {
                DrawForeignKeyEdge(context, edge, ComputeTableRect(src), ComputeTableRect(tgt), dark && !printing && !monochrome,
                    preferences, entities, monochrome: monochrome, printing: printing);
            }
        }

        foreach (CanvasTableNode node in nodes)
        {
            if (selectedOnly && !node.IsSelected)
            {
                continue;
            }

            CanvasTableNode effective = printing || monochrome
                ? new CanvasTableNode
                {
                    SymbolId = node.SymbolId,
                    TableId = node.TableId,
                    DisplayName = node.DisplayName,
                    QualifiedCode = node.QualifiedCode,
                    X = node.X,
                    Y = node.Y,
                    Width = node.Width,
                    Height = node.Height,
                    AccentColor = monochrome ? "#1F2937" : node.AccentColor,
                    IsSelected = false,
                    Columns = node.Columns
                }
                : node;

            DrawTableNode(context, effective, dark && !printing && !monochrome);
        }
        foreach (var shape in shapes ?? [])
        {
            if (selectedOnly && !shape.IsSelected) continue;
            DrawShapeNode(context, printing || monochrome ? shape.ForPrint(monochrome) : shape,
                dark && !printing && !monochrome, preferences: preferences);
        }
    }

    /// <summary>
    /// 使用 Skia/DrawingContext 分层绘制背景网格、BPM 泳道、各类关系/流程连线以及全模型图元卡片。
    /// </summary>
    /// <param name="context">Avalonia 绘图上下文。</param>
    public override void Render(DrawingContext context)
    {
        base.Render(context);

        WorkbenchThemePalette palette = EffectivePalette;
        bool dark = palette.IsDark;
        DiagramDisplayPreferences prefs = DisplayPreferences ?? new DiagramDisplayPreferences();
        IBrush canvasBg = new SolidColorBrush(palette.CanvasBgColor);
        context.FillRectangle(canvasBg, new Rect(Bounds.Size));

        if (prefs.ShowGrid)
        {
            DrawBackgroundGrid(context, palette);
        }

        double zoom = DiagramViewport.NormalizeZoom(ZoomLevel);
        Matrix worldToScreen = Matrix.CreateScale(zoom, zoom) * Matrix.CreateTranslation(_panX, _panY);

        using (context.PushTransform(worldToScreen))
        {
            // 0. 可选打印分页虚线网格（F10 切换）
            if (prefs.ShowPageBreaks)
            {
                DrawPageBreakGrid(context, dark);
            }
            // 1. 底层：BPM 业务流程组织泳道 + 背景分组框（Area / PackageBox）
            foreach (CanvasLaneBand lane in Lanes ?? [])
            {
                DrawSwimlane(context, lane, dark);
            }

            IReadOnlyList<CanvasTableNode> tableNodes = Nodes ?? [];
            IReadOnlyList<CanvasForeignKeyEdge> fkEdges = Edges ?? [];
            IReadOnlyList<CanvasShapeNode> shapeNodes = ShapeNodes ?? [];
            IReadOnlyList<CanvasGenericEdge> genericEdges = GenericEdges ?? [];
            IReadOnlyList<CanvasAnnotationItem> annotations = Annotations ?? [];
            IReadOnlyList<CanvasNoteLinkItem> noteLinks = NoteLinks ?? [];

            DrawSequenceFrames(context, SequenceFrames ?? [], dark, monochrome: false);
            foreach (CanvasAnnotationItem ann in annotations)
            {
                if (IsBackgroundAnnotation(ann.Kind))
                {
                    DrawAnnotation(context, ann, _multiSelectedIds.Contains(ann.AnnotationId), dark);
                }
            }

            Dictionary<string, Rect> symbolRects = new(StringComparer.Ordinal);
            foreach (CanvasTableNode t in tableNodes)
            {
                symbolRects[t.SymbolId] = ComputeTableRect(t);
            }

            foreach (CanvasShapeNode s in shapeNodes)
            {
                symbolRects[s.SymbolId] = ComputeShapeRect(s);
                if (IsBpmContainer(s.Kind)) DrawBpmContainer(context, s, dark);
            }

            foreach (CanvasAnnotationItem a in annotations)
            {
                symbolRects[a.AnnotationId] = ComputeAnnotationRect(a);
            }

            // 2. 连线层：PDM 外键连线 + 通用多模型连线 + 批注虚线（NoteLink）
            var entities = EntityBounds(tableNodes, shapeNodes, annotations);
            foreach (CanvasForeignKeyEdge edge in fkEdges)
            {
                if (symbolRects.TryGetValue(edge.SourceSymbolId, out Rect sr)
                    && symbolRects.TryGetValue(edge.TargetSymbolId, out Rect tr))
                {
                    bool hoverConnected = _hoveredSymbolId is not null
                        && (string.Equals(edge.SourceSymbolId, _hoveredSymbolId, StringComparison.Ordinal)
                            || string.Equals(edge.TargetSymbolId, _hoveredSymbolId, StringComparison.Ordinal));
                    DrawForeignKeyEdge(context, edge, sr, tr, dark, prefs, entities, PreviewPoints(edge), palette, hoverConnected);
                }
            }

            foreach (CanvasGenericEdge edge in genericEdges)
            {
                if (symbolRects.TryGetValue(edge.SourceSymbolId, out Rect sr)
                    && symbolRects.TryGetValue(edge.TargetSymbolId, out Rect tr))
                {
                    DrawGenericEdge(context, edge, sr, tr, dark, prefs, entities);
                }
            }

            foreach (CanvasNoteLinkItem link in noteLinks)
            {
                if (TryGetNoteEndpoint(link.SourceId, out Rect sr, entities)
                    && TryGetNoteEndpoint(link.TargetId, out Rect tr, entities))
                {
                    DrawNoteLink(context, link, sr, tr, dark);
                }
            }

            // 3. 节点层：PDM 物理表卡片 + 通用多模型图形节点 + 前景批注/自由图形
            foreach (CanvasTableNode node in tableNodes)
            {
                bool isHovered = string.Equals(node.SymbolId, _hoveredSymbolId, StringComparison.Ordinal);
                DrawTableNode(context, node, dark, palette, isHovered);
                if (_multiSelectedIds.Contains(node.SymbolId) && !node.IsSelected)
                {
                    DrawMultiSelectOutline(context, symbolRects[node.SymbolId]);
                }
            }

            foreach (CanvasShapeNode shape in shapeNodes)
            {
                bool isHovered = string.Equals(shape.SymbolId, _hoveredSymbolId, StringComparison.Ordinal);
                if (!IsBpmContainer(shape.Kind)) DrawShapeNode(context, shape, dark, palette, isHovered, prefs);
                if (_multiSelectedIds.Contains(shape.SymbolId) && !shape.IsSelected)
                {
                    DrawMultiSelectOutline(context, symbolRects[shape.SymbolId]);
                }
            }

            foreach (CanvasAnnotationItem ann in annotations)
            {
                if (!IsBackgroundAnnotation(ann.Kind))
                {
                    DrawAnnotation(context, ann, _multiSelectedIds.Contains(ann.AnnotationId), dark);
                }
            }

            // 4. 交互覆盖层：对齐吸附参考线、选中外键转折点控点、选中八点缩放控点、框选矩形、橡皮筋连线预览
            DrawAlignmentGuides(context);
            DrawSelectedEdgeBendHandles(context, symbolRects, entities);
            DrawResizeHandlesOverlay(context, symbolRects);
            DrawMarqueeOrZoomBoxOverlay(context);
            DrawRubberBandConnectOverlay(context, symbolRects);
            DrawTableDrag(context);
        }

        // 5. 屏幕空间覆盖层：右上角 CAD 工程标题框 + 右下角缩略图导航鹰眼（Overview Minimap）
        if (!string.IsNullOrWhiteSpace(CanvasTitleBlock) && Bounds.Width >= 560)
        {
            DrawCanvasTitleBlock(context, CanvasTitleBlock!, palette);
        }

        if (prefs.ShowMinimap && Bounds.Width >= 420 && Bounds.Height >= 280)
        {
            DrawOverviewMinimap(context, palette);
        }
        else
        {
            _minimapScreenRect = default;
        }
    }

    /// <summary>
    /// 处理指针按下事件：完整分发 工具箱状态机（选择/框选/缩放控点/抓手/缩放/剪刀删除/点击放置/拖拽连线）。
    /// </summary>
    /// <param name="e">指针按下事件参数。</param>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();

        PointerPoint point = e.GetCurrentPoint(this);
        Point screenPos = point.Position;
        Point worldPos = ScreenToWorld(screenPos);

        // 右键操作：在放置或连线模式下立即退回指针工具（还原 经典右键结束操作手感）
        if (point.Properties.IsRightButtonPressed)
        {
            ContextSymbolId = null;
            if (ActiveTool != CanvasToolMode.Pointer || _connectSourceId is not null || _draggingBendEdge is not null
                || _columnDrag != null || _endpointDrag != null || _isDraggingSelection || _resizingSymbolId is not null)
            {
                CancelActiveInteractiveGestures();
                if (ResetToPointerCommand?.CanExecute(null) == true)
                {
                    ResetToPointerCommand.Execute(null);
                }

                InvalidateVisual();
                e.Handled = true;
            }
            else if (HitTestTopmostSymbolOrAnnotation(worldPos) is { } hit)
            {
                ContextSymbolId = hit;
                SelectSingleSymbol(hit);
            }
            else if (HitTestAnyEdgeOrNoteLink(worldPos) is { } relationId)
            {
                ContextSymbolId = relationId;
                _multiSelectedIds.Clear();
                NotifyMultiSelectChanged();
                SelectForeignKeyCommand?.Execute(relationId);
            }

            return;
        }

        // 优先检测右下角鹰眼缩略图点击/拖拽导航
        if (_minimapScreenRect.Width > 0 && _minimapScreenRect.Contains(screenPos))
        {
            _isMinimapDragging = true;
            PanViewportFromMinimapPoint(screenPos);
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        // 中键或空格抓手平移
        if (point.Properties.IsMiddleButtonPressed || _isSpacePanning || ActiveTool == CanvasToolMode.Grabber)
        {
            _isPanning = true;
            _panPointerStartScreen = screenPos;
            _panOriginX = _panX;
            _panOriginY = _panY;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        // 点击放大 / 缩小工具
        if (ActiveTool is CanvasToolMode.ZoomIn or CanvasToolMode.ZoomOut)
        {
            double factor = ActiveTool == CanvasToolMode.ZoomIn ? 1.2 : 0.82;
            ApplyZoomAtScreenPoint(screenPos, factor);
            e.Handled = true;
            return;
        }

        // 框选缩放工具
        if (ActiveTool == CanvasToolMode.ZoomBox)
        {
            _isZoomBoxing = true;
            _boxStartWorld = worldPos;
            _boxCurrentWorld = worldPos;
            e.Pointer.Capture(this);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 剪刀删除工具：点击任意图元、批注或连线即删除
        if (ActiveTool == CanvasToolMode.Delete)
        {
            string? targetId = HitTestTopmostSymbolOrAnnotation(worldPos) ?? HitTestAnyEdgeOrNoteLink(worldPos);
            if (!string.IsNullOrWhiteSpace(targetId) && DeleteSymbolCommand?.CanExecute(targetId) == true)
            {
                DeleteSymbolCommand.Execute(targetId);
            }

            e.Handled = true;
            return;
        }

        // 属性探针工具：点击图元立即选中并展开属性面板
        if (ActiveTool == CanvasToolMode.Properties)
        {
            string? hitId = HitTestTopmostSymbolOrAnnotation(worldPos) ?? HitTestAnyEdge(worldPos);
            if (!string.IsNullOrWhiteSpace(hitId))
            {
                SelectSingleSymbol(hitId);
                if (DoubleClickSymbolCommand?.CanExecute(hitId) == true)
                {
                    DoubleClickSymbolCommand.Execute(hitId);
                }
            }

            e.Handled = true;
            return;
        }

        // 放置模式（表/视图/实体/流程节点/UML/XSM/EAM/自由符号/批注）：点击精确坐标直接落放
        if (IsPlacementTool(ActiveTool))
        {
            double snappedX = Math.Round(worldPos.X / 8.0) * 8.0;
            double snappedY = Math.Round(worldPos.Y / 8.0) * 8.0;
            CanvasPlaceRequest req = new(ActiveTool, snappedX, snappedY);
            if (PlaceToolCommand?.CanExecute(req) == true)
            {
                _multiSelectedIds.Clear();
                NotifyMultiSelectChanged();
                PlaceToolCommand.Execute(req);
            }

            e.Handled = true;
            return;
        }

        // 拖拽连线模式（外键/CDM/LDM/BPM/UML/NoteLink）：在源图元按下开启橡皮筋连线预览
        if (IsConnectionTool(ActiveTool))
        {
            string? sourceId = HitConnectionEndpoint(worldPos);
            if (!string.IsNullOrWhiteSpace(sourceId) && TryGetNoteEndpoint(sourceId, out Rect srcRect))
            {
                _connectSourceId = sourceId;
                _connectSourceAnchorWorld = srcRect.Center;
                _connectCurrentWorld = worldPos;
                _connectHoverTargetId = null;
                e.Pointer.Capture(this);
                InvalidateVisual();
            }

            e.Handled = true;
            return;
        }

        // ========== Pointer 标准指针模式 ==========
        if (point.Properties.IsLeftButtonPressed && BeginEndpointDrag(worldPos, e.Pointer))
        {
            e.Handled = true;
            return;
        }
        // 0. 优先检测已选中外键连线的转折点控点（拖拽调整路径，双击控点删除转折点）
        if (TryHitSelectedEdgeBendHandle(worldPos, out CanvasForeignKeyEdge? hitBendEdge, out int hitBendIdx,
            out bool isAddMidpoint, out var visibleBends))
        {
            if (!isAddMidpoint && e.ClickCount >= 2 && hitBendEdge is not null && hitBendIdx >= 0 && hitBendIdx < hitBendEdge.BendPoints.Count)
            {
                List<DiagramPoint> updated = hitBendEdge.BendPoints.Select(p => p.Clone()).ToList();
                updated.RemoveAt(hitBendIdx);
                CommitBendPoints(hitBendEdge, updated);
                e.Handled = true;
                return;
            }

            if (hitBendEdge is not null)
            {
                _draggingBendPoints = visibleBends ?? hitBendEdge.BendPoints.Select(p => p.Clone()).ToList();
                if (isAddMidpoint)
                {
                    _draggingBendPoints.Insert(hitBendIdx, new DiagramPoint(Math.Round(worldPos.X, 1), Math.Round(worldPos.Y, 1)));
                }

                _draggingBendEdge = hitBendEdge;
                _draggingBendIndex = hitBendIdx;
                _bendPointer = e.Pointer;
                e.Pointer.Capture(this);
                InvalidateVisual();
                e.Handled = true;
                return;
            }
        }

        // 首击选中后才出现的缩放手柄不应吞掉用户在同一图元边缘的第二击。
        string? hitSymbolId = HitTestTopmostSymbolOrAnnotation(worldPos);
        if (e.ClickCount >= 2 && hitSymbolId is not null)
        {
            SelectSingleSymbol(hitSymbolId);
            if (DoubleClickSymbolCommand?.CanExecute(hitSymbolId) == true) DoubleClickSymbolCommand.Execute(hitSymbolId);
            e.Handled = true;
            return;
        }
        // 1. 优先命中当前选中单图元的 8 个缩放控点
        if (TryHitResizeHandle(worldPos, out string? resizeId, out int handleIdx, out Rect origRect))
        {
            _resizingSymbolId = resizeId;
            _resizeHandleIndex = handleIdx;
            _resizeOriginalRect = origRect;
            _dragPointerStartWorld = worldPos;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        // 2. 命中顶层图元（前景批注 → 通用节点 → 物理表 → 背景分区/包框）
        if (!string.IsNullOrWhiteSpace(hitSymbolId))
        {
            bool isCtrl = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            if (isCtrl)
            {
                if (!_multiSelectedIds.Add(hitSymbolId))
                {
                    _multiSelectedIds.Remove(hitSymbolId);
                }

                NotifyMultiSelectChanged();
                if (SelectSymbolCommand?.CanExecute(hitSymbolId) == true)
                {
                    SelectSymbolCommand.Execute(hitSymbolId);
                }

                InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (!_multiSelectedIds.Contains(hitSymbolId))
            {
                SelectSingleSymbol(hitSymbolId);
            }

            if (point.Properties.IsLeftButtonPressed && BeginColumnDrag(hitSymbolId, worldPos, e.Pointer))
            {
                e.Handled = true;
                return;
            }
            BeginDragSelection(worldPos);
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }

        // 3. 检测外键、通用连线或批注连线点击
        string? hitRelId = HitTestAnyEdgeOrNoteLink(worldPos);
        if (!string.IsNullOrWhiteSpace(hitRelId))
        {
            _multiSelectedIds.Clear();
            NotifyMultiSelectChanged();
            if (SelectForeignKeyCommand?.CanExecute(hitRelId) == true)
            {
                SelectForeignKeyCommand.Execute(hitRelId);
            }
            if (e.ClickCount >= 2 && DoubleClickSymbolCommand?.CanExecute(hitRelId) == true)
                DoubleClickSymbolCommand.Execute(hitRelId);

            e.Handled = true;
            return;
        }

        // 4. 空白区域拖拽开启拉框多选（Marquee Box Select）
        _multiSelectedIds.Clear();
        NotifyMultiSelectChanged();
        if (SelectedLineId() is not null) SelectForeignKeyCommand?.Execute(null);
        _isMarqueeSelecting = true;
        _boxStartWorld = worldPos;
        _boxCurrentWorld = worldPos;
        e.Pointer.Capture(this);
        InvalidateVisual();
        e.Handled = true;
    }

    /// <summary>
    /// 处理指针移动事件：驱动图元多选拖拽与对齐参考线、八点缩放、橡皮筋连线预览、拉框多选及画布平移。
    /// </summary>
    /// <param name="e">指针移动事件参数。</param>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point screenPos = e.GetPosition(this);
        Point worldPos = ScreenToWorld(screenPos);

        // 0. 缩略图鹰眼实时拖拽导航
        if (_isMinimapDragging)
        {
            PanViewportFromMinimapPoint(screenPos);
            e.Handled = true;
            return;
        }

        if (_columnDrag != null || _endpointDrag != null)
        {
            _tableDragPoint = worldPos;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 0.5 外键连线转折点拖拽
        if (_draggingBendPoints is not null && _draggingBendIndex >= 0 && _draggingBendIndex < _draggingBendPoints.Count)
        {
            _draggingBendPoints[_draggingBendIndex].X = Math.Round(worldPos.X / 8.0) * 8.0;
            _draggingBendPoints[_draggingBendIndex].Y = Math.Round(worldPos.Y / 8.0) * 8.0;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 1. 橡皮筋拖拽连线预览
        if (_connectSourceId is not null)
        {
            _connectCurrentWorld = worldPos;
            string? hovered = HitConnectionEndpoint(worldPos);
            _connectHoverTargetId = !string.IsNullOrWhiteSpace(hovered) && !string.Equals(hovered, _connectSourceId, StringComparison.Ordinal)
                ? hovered
                : null;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 2. 八点控点实时缩放
        if (_resizingSymbolId is not null && _resizeHandleIndex >= 0)
        {
            Rect updated = ComputeResizedRect(_resizeOriginalRect, _resizeHandleIndex, worldPos - _dragPointerStartWorld);
            ApplyLocalSymbolRect(_resizingSymbolId, updated);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 3. 单图元或多图元整体拖拽 + 自动对齐吸附参考线
        if (_isDraggingSelection && _dragOrigins.Count > 0)
        {
            double dx = Math.Round((worldPos.X - _dragPointerStartWorld.X) / 8.0) * 8.0;
            double dy = Math.Round((worldPos.Y - _dragPointerStartWorld.Y) / 8.0) * 8.0;

            _snapGuideX = null;
            _snapGuideY = null;

            // 单图元拖拽时执行邻居边线/中心线 6px 智能对齐吸附
            if (_dragOrigins.Count == 1)
            {
                KeyValuePair<string, (double X, double Y)> primary = _dragOrigins.First();
                double candidateX = primary.Value.X + dx;
                double candidateY = primary.Value.Y + dy;
                ApplySnapGuides(primary.Key, ref candidateX, ref candidateY);
                dx = candidateX - primary.Value.X;
                dy = candidateY - primary.Value.Y;
            }

            foreach (KeyValuePair<string, (double X, double Y)> kv in _dragOrigins)
            {
                ApplyLocalSymbolPosition(kv.Key, kv.Value.X + dx, kv.Value.Y + dy);
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 4. 拉框多选或框选缩放预览
        if (_isMarqueeSelecting || _isZoomBoxing)
        {
            _boxCurrentWorld = worldPos;
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 5. 平移画布
        if (_isPanning)
        {
            _panX = _panOriginX + (screenPos.X - _panPointerStartScreen.X);
            _panY = _panOriginY + (screenPos.Y - _panPointerStartScreen.Y);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 6. 空闲悬停探测：触发实体悬停高亮与关联外键联动高亮
        string? hoveredId = HitTestTopmostSymbolOrAnnotation(worldPos);
        if (!string.Equals(hoveredId, _hoveredSymbolId, StringComparison.Ordinal))
        {
            _hoveredSymbolId = hoveredId;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// 处理指针移出画布事件：清理悬停高亮状态。
    /// </summary>
    /// <param name="e">指针移出事件参数。</param>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoveredSymbolId is not null)
        {
            _hoveredSymbolId = null;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// 处理指针释放事件：提交拖拽连线、八点缩放、单/多图元移动、框选结果或框选缩放。
    /// </summary>
    /// <param name="e">指针释放事件参数。</param>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (FinishTableDrag(e))
        {
            e.Handled = true;
            return;
        }

        if (_isMinimapDragging)
        {
            _isMinimapDragging = false;
            e.Pointer.Capture(null);
            RecordViewSnapshot();
            e.Handled = true;
            return;
        }

        if (_draggingBendEdge is not null && _draggingBendPoints is { } draft)
        {
            CanvasForeignKeyEdge finishedEdge = _draggingBendEdge;
            ClearBendPreview();
            // 文档切换或撤销会重建投影，旧的鼠标手势不能覆盖新的文档状态。
            if (Edges?.Contains(finishedEdge) == true && !draft.Select(p => (p.X, p.Y))
                .SequenceEqual(finishedEdge.BendPoints.Select(p => (p.X, p.Y))))
                CommitBendPoints(finishedEdge, draft);
            e.Handled = true;
            return;
        }

        // 1. 完成橡皮筋连线
        if (_connectSourceId is not null)
        {
            string sourceId = _connectSourceId;
            string? targetId = ActiveTool == CanvasToolMode.ConnectNoteLink
                ? HitConnectionEndpoint(ScreenToWorld(e.GetPosition(this))) : _connectHoverTargetId;
            _connectSourceId = null;
            _connectHoverTargetId = null;
            e.Pointer.Capture(null);
            InvalidateVisual();

            if (!string.IsNullOrWhiteSpace(targetId) && !string.Equals(sourceId, targetId, StringComparison.Ordinal))
            {
                CanvasConnectRequest req = new(ActiveTool, sourceId, targetId);
                if (ConnectSymbolsCommand?.CanExecute(req) == true)
                {
                    _multiSelectedIds.Clear();
                    NotifyMultiSelectChanged();
                    ConnectSymbolsCommand.Execute(req);
                }
            }

            e.Handled = true;
            return;
        }

        // 2. 完成八点控点缩放
        if (_resizingSymbolId is not null)
        {
            string symId = _resizingSymbolId;
            _resizingSymbolId = null;
            _resizeHandleIndex = -1;
            e.Pointer.Capture(null);

            if (TryGetSymbolRect(symId, out Rect finalRect))
            {
                CanvasResizeRequest req = new(symId, finalRect.X, finalRect.Y, finalRect.Width, finalRect.Height);
                if (ResizeSymbolCommand?.CanExecute(req) == true)
                {
                    ResizeSymbolCommand.Execute(req);
                }
            }

            e.Handled = true;
            return;
        }

        // 3. 完成单/多图元拖拽并提交单条可撤销移动命令
        if (_isDraggingSelection)
        {
            _isDraggingSelection = false;
            _snapGuideX = null;
            _snapGuideY = null;
            e.Pointer.Capture(null);

            Dictionary<string, (double X, double Y)> movedPositions = new(StringComparer.Ordinal);
            foreach (KeyValuePair<string, (double X, double Y)> kv in _dragOrigins)
            {
                if (TryGetSymbolRect(kv.Key, out Rect currentRect)
                    && (Math.Abs(currentRect.X - kv.Value.X) >= 1.0 || Math.Abs(currentRect.Y - kv.Value.Y) >= 1.0))
                {
                    movedPositions[kv.Key] = (currentRect.X, currentRect.Y);
                }
            }

            _dragOrigins.Clear();
            InvalidateVisual();

            if (movedPositions.Count == 1)
            {
                KeyValuePair<string, (double X, double Y)> single = movedPositions.First();
                bool isAnnotation = (Annotations ?? []).Any(a => string.Equals(a.AnnotationId, single.Key, StringComparison.Ordinal));
                if (!isAnnotation && MoveSymbolCommand?.CanExecute(new SymbolMovedEventArgs(single.Key, single.Value.X, single.Value.Y)) == true)
                {
                    MoveSymbolCommand.Execute(new SymbolMovedEventArgs(single.Key, single.Value.X, single.Value.Y));
                }
                else if (MultiMoveSymbolsCommand?.CanExecute(new CanvasMultiMoveRequest(movedPositions)) == true)
                {
                    MultiMoveSymbolsCommand.Execute(new CanvasMultiMoveRequest(movedPositions));
                }
            }
            else if (movedPositions.Count > 1)
            {
                CanvasMultiMoveRequest req = new(movedPositions);
                if (MultiMoveSymbolsCommand?.CanExecute(req) == true)
                {
                    MultiMoveSymbolsCommand.Execute(req);
                }
            }

            e.Handled = true;
            return;
        }

        // 4. 完成拉框多选
        if (_isMarqueeSelecting)
        {
            _isMarqueeSelecting = false;
            e.Pointer.Capture(null);
            Rect box = NormalizeBox(_boxStartWorld, _boxCurrentWorld);
            if (box.Width >= 4 || box.Height >= 4)
            {
                SelectAllInWorldBox(box);
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 5. 完成框选区域缩放
        if (_isZoomBoxing)
        {
            _isZoomBoxing = false;
            e.Pointer.Capture(null);
            Rect box = NormalizeBox(_boxStartWorld, _boxCurrentWorld);
            if (box.Width >= 20 && box.Height >= 20 && Bounds.Width > 40 && Bounds.Height > 40)
            {
                DiagramViewport before = CurrentNavigation.Viewport;
                var region = new Rect(before.ToView(box.TopLeft), before.ToView(box.BottomRight));
                CurrentNavigation.MoveTo(before.ZoomToRegion(region, Bounds.Size));
            }

            if (ResetToPointerCommand?.CanExecute(null) == true)
            {
                ResetToPointerCommand.Execute(null);
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (_isPanning)
        {
            _isPanning = false;
            e.Pointer.Capture(null);
            RecordViewSnapshot();
            e.Handled = true;
        }
    }

    /// <summary>
    /// 处理画布键盘快捷键：Esc 复位指针、Delete 删除选中、Ctrl+A 全选、Space 开启临时抓手平移。
    /// </summary>
    /// <param name="e">按键按下事件参数。</param>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Alt)
        {
            string? selected = _multiSelectedIds.Count == 1 ? _multiSelectedIds.First()
                : _multiSelectedIds.Count == 0 ? SelectedLineId()
                    ?? ShapeNodes?.FirstOrDefault(n => n.IsSelected)?.SymbolId ?? Nodes?.FirstOrDefault(n => n.IsSelected)?.SymbolId : null;
            if (selected is not null && DoubleClickSymbolCommand?.CanExecute(selected) == true)
            {
                DoubleClickSymbolCommand.Execute(selected);
                e.Handled = true;
            }
            return;
        }

        if (e.Key == Key.Escape)
        {
            CancelActiveInteractiveGestures();
            if (ResetToPointerCommand?.CanExecute(null) == true)
            {
                ResetToPointerCommand.Execute(null);
            }

            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Space)
        {
            _isSpacePanning = true;
            Cursor = new Cursor(StandardCursorType.Hand);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete)
        {
            List<string> targets = _multiSelectedIds.ToList();
            if (targets.Count == 0)
            {
                // 连线没有缩放手柄，删除时必须独立于图元的缩放选区解析目标。
                string? single = SelectedLineId() ?? GetSingleSelectedSymbolId();
                if (!string.IsNullOrWhiteSpace(single))
                {
                    targets.Add(single);
                }
            }

            foreach (string id in targets)
            {
                if (DeleteSymbolCommand?.CanExecute(id) == true)
                {
                    DeleteSymbolCommand.Execute(id);
                }
            }

            _multiSelectedIds.Clear();
            NotifyMultiSelectChanged();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.A && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            _multiSelectedIds.Clear();
            foreach (CanvasTableNode n in Nodes ?? []) _multiSelectedIds.Add(n.SymbolId);
            foreach (CanvasShapeNode s in ShapeNodes ?? []) _multiSelectedIds.Add(s.SymbolId);
            foreach (CanvasAnnotationItem a in Annotations ?? []) _multiSelectedIds.Add(a.AnnotationId);
            NotifyMultiSelectChanged();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        // 源文件 F5~F10 画布视图导航快捷键
        if (e.Key == Key.F5)
        {
            ResetActualSizeViewport();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F6)
        {
            ApplyZoomAtScreenPoint(new Point(Bounds.Width / 2, Bounds.Height / 2), 1.2);
            RecordViewSnapshot();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F7)
        {
            ApplyZoomAtScreenPoint(new Point(Bounds.Width / 2, Bounds.Height / 2), 0.82);
            RecordViewSnapshot();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F8)
        {
            FitAllToViewport();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F9)
        {
            if ((e.KeyModifiers & KeyModifiers.Shift) != 0) NavigateViewForward();
            else NavigateViewBack();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F10)
        {
            DiagramDisplayPreferences prefs = DisplayPreferences ?? new DiagramDisplayPreferences();
            prefs.ShowPageBreaks = !prefs.ShowPageBreaks;
            DisplayPreferences = prefs.Clone();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    /// <summary>
    /// 处理按键释放事件：松开空格键后恢复当前工具默认光标。
    /// </summary>
    /// <param name="e">按键释放事件参数。</param>
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _isSpacePanning = false;
            UpdateCursorForActiveTool();
            e.Handled = true;
        }
    }

    /// <summary>
    /// 处理鼠标滚轮缩放，以当前指针所在世界坐标为缩放中心。
    /// </summary>
    /// <param name="e">滚轮事件参数。</param>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Delta.Y != 0)
        {
            long tick = Environment.TickCount64;
            DiagramViewport view = CurrentNavigation.Viewport;
            double factor = e.Delta.Y > 0 ? DiagramViewport.ZoomStep : 1 / DiagramViewport.ZoomStep;
            CurrentNavigation.MoveTo(view.ZoomAt(view.Zoom * factor, e.GetPosition(this)),
                mergeWithLast: _lastWheelTick != 0 && tick - _lastWheelTick < 300);
            _lastWheelTick = tick;
        }

        e.Handled = true;
    }

    /// <summary>
    /// 绘制 BPM 水平组织单元泳道（含左侧带强调色的泳道标题条与柔和底色）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="lane">泳道渲染数据。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawSwimlane(DrawingContext context, CanvasLaneBand lane, bool dark)
    {
        Color accent = TryParseColor(lane.AccentColor, Color.Parse("#1677FF"));
        Rect rect = new(lane.X, lane.Y, lane.Width, lane.Height);

        IBrush laneBg = new SolidColorBrush(Color.FromArgb(dark ? (byte)28 : (byte)16, accent.R, accent.G, accent.B));
        IPen laneBorder = new Pen(new SolidColorBrush(Color.FromArgb(dark ? (byte)120 : (byte)85, accent.R, accent.G, accent.B)), 1.2);
        context.DrawRectangle(laneBg, laneBorder, rect, 8, 8);

        // 左侧 72px 组织角色标识条
        Rect headerBand = new(rect.X, rect.Y, 76, rect.Height);
        IBrush headerFill = new SolidColorBrush(Color.FromArgb(dark ? (byte)70 : (byte)36, accent.R, accent.G, accent.B));
        context.DrawRectangle(headerFill, laneBorder, headerBand, 8, 8);

        IBrush titleBrush = new SolidColorBrush(dark ? Color.Parse("#F1F5F9") : Color.Parse("#0F172A"));
        FormattedText laneTitle = CreateText(lane.Name, 12, FontWeight.SemiBold, titleBrush, 68);
        context.DrawText(laneTitle, new Point(headerBand.X + 6, headerBand.Center.Y - laneTitle.Height / 2));
    }

    /// <summary>
    /// 按节点形状类别分发绘制 CDM、LDM、PDM 视图、BPM 流程节点、OOM 三段式 UML 类框或 PRJ 项目文档节点。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">通用节点渲染快照。</param>
    /// <param name="dark">是否暗色模式。</param>
    /// <param name="palette">可选当前主题语义色板。</param>
    /// <param name="isHovered">是否处于指针悬停状态。</param>
    /// <param name="preferences">用于实体属性分列及可见性的图纸偏好。</param>
    private static void DrawShapeNode(
        DrawingContext context,
        CanvasShapeNode node,
        bool dark,
        WorkbenchThemePalette? palette = null,
        bool isHovered = false,
        DiagramDisplayPreferences? preferences = null)
    {
        WorkbenchThemePalette p = palette ?? (dark ? WorkbenchThemeCatalog.ObsidianDark : WorkbenchThemeCatalog.ClassicCad);
        switch (node.Kind)
        {
            case DiagramSymbolKind.BpmStart:
                DrawBpmCircleNode(context, node, isEndEvent: false, dark);
                break;

            case DiagramSymbolKind.BpmEnd:
                DrawBpmCircleNode(context, node, isEndEvent: true, dark);
                break;

            case DiagramSymbolKind.BpmDecision:
            case DiagramSymbolKind.BpmSynchronization:
                DrawDiamondNode(context, node, dark);
                break;

            case DiagramSymbolKind.BpmResource:
                DrawCylinderNode(context, node, dark);
                break;
            case DiagramSymbolKind.BpmVariable:
            case DiagramSymbolKind.BpmBoundaryEvent:
            case DiagramSymbolKind.BpmMessageFormat:
            case DiagramSymbolKind.BpmChoreographyTask:
            case DiagramSymbolKind.BpmConversationNode:
            case DiagramSymbolKind.BpmProcessShortcut:
            case DiagramSymbolKind.BpmFileObject:
            case DiagramSymbolKind.BpmExtendedObject:
                DrawBpmnNode(context, node, dark);
                break;

            case DiagramSymbolKind.BpmProcess:
            case DiagramSymbolKind.BpmSubProcess:
                DrawBpmProcessBox(context, node, dark);
                break;

            case DiagramSymbolKind.InheritanceHub:
                DrawInheritanceHub(context, node, p, isHovered);
                break;

            case DiagramSymbolKind.UmlClassifier:
                DrawUmlClassBox(context, node, p, isHovered);
                break;

            case DiagramSymbolKind.UmlActor:
                DrawUmlActor(context, node, dark);
                break;

            case DiagramSymbolKind.UmlUseCase:
                DrawUmlUseCase(context, node, dark);
                break;

            case DiagramSymbolKind.UmlLifeline:
                DrawUmlLifeline(context, node, dark);
                break;

            case DiagramSymbolKind.UmlInitialState:
                DrawUmlInitialOrFinalState(context, node, isFinal: false, dark);
                break;

            case DiagramSymbolKind.UmlFinalState:
                DrawUmlInitialOrFinalState(context, node, isFinal: true, dark);
                break;

            case DiagramSymbolKind.UmlState:
            case DiagramSymbolKind.UmlActivityAction:
                DrawBpmProcessBox(context, node, dark);
                break;

            case DiagramSymbolKind.UmlComponent:
                DrawUmlComponentBox(context, node, dark);
                break;

            case DiagramSymbolKind.UmlNode:
                DrawUmlDeploymentCube(context, node, dark);
                break;

            case DiagramSymbolKind.DmmSource:
            case DiagramSymbolKind.DmmTarget:
                DrawCylinderNode(context, node, dark);
                break;

            case DiagramSymbolKind.DmmTransform:
                DrawBpmProcessBox(context, node, dark);
                break;

            case DiagramSymbolKind.DmmObject:
            case DiagramSymbolKind.EamNode:
            case DiagramSymbolKind.XsmElement:
            case DiagramSymbolKind.XsmComplexType:
            case DiagramSymbolKind.XsmAttribute:
            case DiagramSymbolKind.XsmSimpleType:
            case DiagramSymbolKind.XsmAttributeGroup:
            case DiagramSymbolKind.XsmGroup:
            case DiagramSymbolKind.XsmGroupParticle:
            case DiagramSymbolKind.XsmAny:
                DrawNativeObject(context, node, dark);
                break;

            default:
                DrawStructuredCardNode(context, node, p, isHovered, preferences);
                break;
        }
    }

    /// <summary>按原图符的实际边界绘制模型对象，缩小图符时同步裁剪文字与命中区。</summary>
    private static void DrawNativeObject(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        var rect = ComputeShapeRect(node);
        var accent = new SolidColorBrush(TryParseColor(node.AccentColor, Color.Parse("#1677FF")));
        var background = new SolidColorBrush(dark ? Color.Parse("#1E2636") : Colors.White);
        context.DrawRectangle(background, new Pen(node.IsSelected ? Brushes.DodgerBlue : accent, node.IsSelected ? 2.5 : 1), rect, 3, 3);
        if (rect.Width < 5 || rect.Height < 4) return;
        using var clip = context.PushClip(rect);
        var foreground = dark ? Brushes.WhiteSmoke : Brushes.Black;
        var title = CreateText(node.Title, 12, FontWeight.SemiBold, foreground, Math.Max(1, rect.Width - 8));
        bool showType = rect.Height >= 42 && node.Stereotype.Length > 0;
        if (showType)
            context.DrawText(CreateText(node.Stereotype, 10, FontWeight.Normal, accent, Math.Max(1, rect.Width - 8)), new Point(rect.X + 4, rect.Y + 2));
        context.DrawText(title, new Point(rect.X + 4, showType ? rect.Y + 17 : rect.Y + Math.Max(0, (rect.Height - title.Height) / 2)));
    }

    /// <summary>
    /// 绘制 BPM 开始事件（绿色圆）或结束事件（红色双圆）节点。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="isEndEvent">是否为结束事件。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawBpmCircleNode(DrawingContext context, CanvasShapeNode node, bool isEndEvent, bool dark)
    {
        Rect rect = ComputeShapeRect(node);
        double radius = Math.Min(rect.Width, rect.Height) / 2.0 - 2;
        Point center = rect.Center;
        Color accent = isEndEvent ? Color.Parse("#FF4D4F") : Color.Parse("#52C41A");

        if (node.IsSelected)
        {
            context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(140, 22, 119, 255)), 3.2), center, radius + 4, radius + 4);
        }

        IBrush fill = new SolidColorBrush(Color.FromArgb(dark ? (byte)64 : (byte)36, accent.R, accent.G, accent.B));
        context.DrawEllipse(fill, new Pen(new SolidColorBrush(accent), isEndEvent ? 3.2 : 2.2), center, radius, radius);
        if (isEndEvent)
        {
            context.DrawEllipse(new SolidColorBrush(accent), null, center, radius * 0.56, radius * 0.56);
        }

        IBrush textBrush = new SolidColorBrush(dark ? Color.Parse("#F8FAFC") : Color.Parse("#1E293B"));
        FormattedText label = CreateText(node.Title, 11, FontWeight.SemiBold, textBrush, 96);
        context.DrawText(label, new Point(center.X - label.Width / 2, rect.Bottom + 2));
    }

    /// <summary>
    /// 绘制 BPM 菱形决策网关或并行同步网关节点。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawDiamondNode(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        Rect rect = ComputeShapeRect(node);
        Color accent = TryParseColor(node.AccentColor, Color.Parse("#FA8C16"));

        StreamGeometry diamond = new();
        using (StreamGeometryContext geo = diamond.Open())
        {
            geo.BeginFigure(new Point(rect.Center.X, rect.Top), isFilled: true);
            geo.LineTo(new Point(rect.Right, rect.Center.Y));
            geo.LineTo(new Point(rect.Center.X, rect.Bottom));
            geo.LineTo(new Point(rect.Left, rect.Center.Y));
            geo.EndFigure(isClosed: true);
        }

        IBrush fill = new SolidColorBrush(dark ? Color.Parse("#2B2318") : Color.Parse("#FFF7E6"));
        IPen border = new Pen(new SolidColorBrush(node.IsSelected ? Color.Parse("#1677FF") : accent), node.IsSelected ? 2.6 : 1.8);
        context.DrawGeometry(fill, border, diamond);

        IBrush textBrush = new SolidColorBrush(dark ? Color.Parse("#FFF7E6") : Color.Parse("#873800"));
        string display = node.Kind == DiagramSymbolKind.BpmSynchronization ? $"+ {node.Title}" : node.Title;
        FormattedText label = CreateText(display, 11.5, FontWeight.SemiBold, textBrush, rect.Width - 18);
        context.DrawText(label, new Point(rect.Center.X - label.Width / 2, rect.Center.Y - label.Height / 2));
    }

    /// <summary>
    /// 绘制 BPM 圆柱形业务资源/数据存储节点。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawCylinderNode(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        Rect rect = ComputeShapeRect(node);
        Color accent = TryParseColor(node.AccentColor, Color.Parse("#13C2C2"));
        double capRy = 10;

        IBrush bodyFill = new SolidColorBrush(dark ? Color.Parse("#152A2E") : Color.Parse("#E6FFFB"));
        IPen border = new Pen(new SolidColorBrush(node.IsSelected ? Color.Parse("#1677FF") : accent), node.IsSelected ? 2.4 : 1.6);

        Rect bodyRect = new(rect.X, rect.Y + capRy, rect.Width, rect.Height - capRy * 2);
        context.DrawRectangle(bodyFill, border, bodyRect);
        context.DrawEllipse(bodyFill, border, new Point(rect.Center.X, rect.Bottom - capRy), rect.Width / 2, capRy);
        context.DrawEllipse(new SolidColorBrush(dark ? Color.Parse("#1A393E") : Color.Parse("#B5F5EC")), border, new Point(rect.Center.X, rect.Top + capRy), rect.Width / 2, capRy);

        IBrush titleBrush = new SolidColorBrush(dark ? Color.Parse("#E6FFFB") : Color.Parse("#00474F"));
        FormattedText title = CreateText(node.Title, 11.5, FontWeight.SemiBold, titleBrush, rect.Width - 16);
        context.DrawText(title, new Point(rect.Center.X - title.Width / 2, rect.Center.Y - title.Height / 2 + 2));
    }

    /// <summary>
    /// 绘制 BPM 圆角矩形流程活动或双边框复合子流程节点。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawBpmProcessBox(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        Rect rect = ComputeShapeRect(node);
        Color accent = TryParseColor(node.AccentColor, Color.Parse("#1677FF"));

        context.DrawRectangle(new SolidColorBrush(Color.FromArgb(dark ? (byte)85 : (byte)22, 15, 23, 42)), null, new Rect(rect.X + 2, rect.Y + 3, rect.Width, rect.Height), 12, 12);

        if (node.IsSelected)
        {
            context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(140, 22, 119, 255)), 3.0), rect.Inflate(3), 14, 14);
        }

        IBrush bg = new SolidColorBrush(dark ? Color.Parse("#1E2636") : Color.Parse("#FFFFFF"));
        IPen border = new Pen(new SolidColorBrush(node.IsSelected ? Color.Parse("#1677FF") : accent), node.IsSelected ? 2.2 : 1.6);
        context.DrawRectangle(bg, border, rect, 12, 12);

        if (node.Kind == DiagramSymbolKind.BpmSubProcess)
        {
            context.DrawRectangle(null, new Pen(new SolidColorBrush(accent), 1.0), rect.Deflate(4), 9, 9);
        }

        IBrush titleBrush = new SolidColorBrush(dark ? Color.Parse("#F1F5F9") : Color.Parse("#141414"));
        IBrush subBrush = new SolidColorBrush(dark ? Color.Parse("#94A3B8") : Color.Parse("#64748B"));

        FormattedText title = CreateText(node.Title, 12.5, FontWeight.SemiBold, titleBrush, rect.Width - 20);
        context.DrawText(title, new Point(rect.Center.X - title.Width / 2, rect.Y + 14));

        if (!string.IsNullOrWhiteSpace(node.Subtitle))
        {
            FormattedText sub = CreateText(node.Subtitle, 10.5, FontWeight.Normal, subBrush, rect.Width - 20);
            context.DrawText(sub, new Point(rect.Center.X - sub.Width / 2, rect.Y + 36));
        }

        if (node.Kind == DiagramSymbolKind.BpmSubProcess)
        {
            Rect badge = new(rect.Center.X - 7, rect.Bottom - 16, 14, 12);
            context.DrawRectangle(null, new Pen(new SolidColorBrush(accent), 1.1), badge, 2, 2);
            FormattedText plus = CreateText("+", 10, FontWeight.Bold, new SolidColorBrush(accent), 12);
            context.DrawText(plus, new Point(badge.X + 3.5, badge.Y - 1));
        }
    }

    /// <summary>
    /// 绘制 CDM/LDM 继承三角枢纽节点（支持主题自适应、选中蓝圈与悬停高亮）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="p">当前主题语义色板。</param>
    /// <param name="isHovered">是否处于指针悬停状态。</param>
    private static void DrawInheritanceHub(DrawingContext context, CanvasShapeNode node, WorkbenchThemePalette p, bool isHovered)
    {
        Rect rect = ComputeShapeRect(node);
        Color accent = node.IsSelected ? p.SelectionColor : (isHovered ? p.HoverColor : p.PkBadgeColor);

        if (node.IsSelected || isHovered)
        {
            context.DrawRectangle(
                null,
                new Pen(new SolidColorBrush(Color.FromArgb(135, accent.R, accent.G, accent.B)), node.IsSelected ? 2.6 : 1.8),
                rect.Inflate(3),
                3,
                3);
        }

        StreamGeometry triangle = new();
        using (StreamGeometryContext geo = triangle.Open())
        {
            geo.BeginFigure(new Point(rect.Center.X, rect.Top), isFilled: true);
            geo.LineTo(new Point(rect.Right, rect.Bottom));
            geo.LineTo(new Point(rect.Left, rect.Bottom));
            geo.EndFigure(isClosed: true);
        }

        IBrush fill = new SolidColorBrush(p.IsDark ? Color.Parse("#2B2318") : Color.Parse("#FFF7E6"));
        context.DrawGeometry(fill, new Pen(new SolidColorBrush(accent), node.IsSelected ? 2.2 : 1.7), triangle);

        FormattedText label = CreateText("ISA", 10, FontWeight.Bold, new SolidColorBrush(accent), rect.Width);
        context.DrawText(label, new Point(rect.Center.X - label.Width / 2, rect.Center.Y + 2));
    }

    /// <summary>
    /// 绘制标准 OOM UML 三段式类框（构造型与类名区 | 属性字段区 | 方法操作区），完整适配当前主题色板。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">UML 分类器快照。</param>
    /// <param name="p">当前主题语义色板。</param>
    /// <param name="isHovered">是否悬停高亮。</param>
    private static void DrawUmlClassBox(DrawingContext context, CanvasShapeNode node, WorkbenchThemePalette p, bool isHovered)
    {
        Rect rect = ComputeShapeRect(node);
        Color accent = TryParseColor(node.AccentColor, p.SelectionColor);
        double radius = p.CardCornerRadius;

        context.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(p.IsDark ? (byte)85 : (byte)18, 15, 23, 42)),
            null,
            new Rect(rect.X + 2, rect.Y + 3, rect.Width, rect.Height),
            radius,
            radius);
        if (node.IsSelected)
        {
            context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(145, p.SelectionColor.R, p.SelectionColor.G, p.SelectionColor.B)), 2.8), rect.Inflate(3.0), radius + 2, radius + 2);
        }
        else if (isHovered)
        {
            context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(135, p.HoverColor.R, p.HoverColor.G, p.HoverColor.B)), 2.0), rect.Inflate(2.0), radius + 1, radius + 1);
        }

        Color borderColor = node.IsSelected ? p.SelectionColor : (isHovered ? p.HoverColor : p.TableBorderColor);
        IBrush cardBg = new SolidColorBrush(p.TableBgColor);
        IPen borderPen = new Pen(new SolidColorBrush(borderColor), node.IsSelected ? 2.0 : 1.35);
        context.DrawRectangle(cardBg, borderPen, rect, radius, radius);

        // 顶栏（构造型 + 类名）
        double umlHeaderH = string.IsNullOrWhiteSpace(node.Stereotype) ? 40 : 50;
        Color headerTint = BlendColors(p.TableHeaderBgColor, accent, p.IsDark ? 0.16 : 0.18);
        double innerRadius = Math.Max(0, radius - 0.5);
        context.DrawRectangle(new SolidColorBrush(headerTint), null, new Rect(rect.X + 1, rect.Y + 1, rect.Width - 2, umlHeaderH), innerRadius, innerRadius);

        IBrush titleBrush = new SolidColorBrush(p.TableHeaderFgColor);
        IBrush stereoBrush = new SolidColorBrush(p.TableMutedTextColor);
        IBrush memberBrush = new SolidColorBrush(p.TableTextColor);

        double yCursor = rect.Y + 6;
        if (!string.IsNullOrWhiteSpace(node.Stereotype))
        {
            FormattedText stereo = CreateText(node.Stereotype, 10, FontWeight.Medium, stereoBrush, rect.Width - 16);
            context.DrawText(stereo, new Point(rect.Center.X - stereo.Width / 2, yCursor));
            yCursor += 14;
        }

        FormattedText clsTitle = CreateText(node.Title, 12.5, FontWeight.Bold, titleBrush, rect.Width - 16);
        context.DrawText(clsTitle, new Point(rect.Center.X - clsTitle.Width / 2, yCursor));

        // 第一分割线与属性区
        double sec1Top = rect.Y + umlHeaderH;
        IPen sepPen = new Pen(new SolidColorBrush(p.TableBorderColor), 1.0);
        context.DrawLine(sepPen, new Point(rect.X, sec1Top), new Point(rect.Right, sec1Top));

        double lineY = sec1Top + 5;
        foreach (string attrLine in node.SectionOneLines)
        {
            FormattedText txt = CreateText(attrLine, 11, FontWeight.Normal, memberBrush, rect.Width - 18);
            context.DrawText(txt, new Point(rect.X + 10, lineY));
            lineY += 20;
        }

        if (node.SectionOneLines.Count == 0)
        {
            lineY += 14;
        }

        // 第二分割线与方法区
        if (node.SectionTwoLines.Count > 0)
        {
            lineY += 3;
            context.DrawLine(sepPen, new Point(rect.X, lineY), new Point(rect.Right, lineY));
            lineY += 5;
            foreach (string opLine in node.SectionTwoLines)
            {
                FormattedText txt = CreateText(opLine, 11, FontWeight.Normal, memberBrush, rect.Width - 18);
                context.DrawText(txt, new Point(rect.X + 10, lineY));
                lineY += 20;
            }
        }
    }

    /// <summary>
    /// 绘制 CDM 概念实体、LDM 逻辑实体、PDM 数据库视图与 PRJ 项目文档的结构化 CAD 卡片。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">结构化卡片节点快照。</param>
    /// <param name="p">当前主题语义色板。</param>
    /// <param name="isHovered">是否处于指针悬停状态。</param>
    /// <param name="preferences">实体属性的可见列设置。</param>
    private static void DrawStructuredCardNode(DrawingContext context, CanvasShapeNode node, WorkbenchThemePalette p,
        bool isHovered, DiagramDisplayPreferences? preferences)
    {
        Rect rect = ComputeShapeRect(node);
        Color accent = TryParseColor(node.AccentColor, p.SelectionColor);
        double radius = p.CardCornerRadius;

        context.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(p.IsDark ? (byte)85 : (byte)18, 15, 23, 42)),
            null,
            new Rect(rect.X + 2, rect.Y + 3, rect.Width, rect.Height),
            radius,
            radius);
        if (node.IsSelected)
        {
            context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(145, p.SelectionColor.R, p.SelectionColor.G, p.SelectionColor.B)), 2.8), rect.Inflate(3.0), radius + 2, radius + 2);
        }
        else if (isHovered)
        {
            context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(135, p.HoverColor.R, p.HoverColor.G, p.HoverColor.B)), 2.0), rect.Inflate(2.0), radius + 1, radius + 1);
        }

        Color borderColor = node.IsSelected ? p.SelectionColor : (isHovered ? p.HoverColor : p.TableBorderColor);
        IBrush bg = new SolidColorBrush(p.TableBgColor);
        IPen border = new Pen(new SolidColorBrush(borderColor), node.IsSelected ? 2.0 : 1.35);
        context.DrawRectangle(bg, border, rect, radius, radius);

        double innerRadius = Math.Max(0, radius - 0.5);
        Color headerTint = BlendColors(p.TableHeaderBgColor, accent, p.IsDark ? 0.14 : 0.20);
        Rect headerRect = new(rect.X + 1, rect.Y + 1, rect.Width - 2, HeaderHeight);
        context.DrawRectangle(new SolidColorBrush(headerTint), null, headerRect, innerRadius, innerRadius);

        IBrush titleBrush = new SolidColorBrush(p.TableHeaderFgColor);
        IBrush subBrush = new SolidColorBrush(p.TableMutedTextColor);

        string headerText = string.IsNullOrWhiteSpace(node.Stereotype) ? node.Title : $"{node.Stereotype} {node.Title}";
        FormattedText title = CreateText(headerText, 12.5, FontWeight.Bold, titleBrush, rect.Width - 20);
        context.DrawText(title, new Point(rect.Center.X - title.Width / 2, rect.Y + 7));

        FormattedText sub = CreateText(node.Subtitle, 10.5, FontWeight.Normal, subBrush, rect.Width - 20);
        context.DrawText(sub, new Point(rect.Center.X - sub.Width / 2, rect.Y + 25));

        IPen sepPen = new Pen(new SolidColorBrush(p.TableBorderColor), 1.0);
        context.DrawLine(sepPen, new Point(rect.X, rect.Y + HeaderHeight), new Point(rect.Right, rect.Y + HeaderHeight));

        if (node.EntityAttributeRows is { } rows)
        {
            DrawEntityAttributeRows(context, rect, rows, preferences ?? new DiagramDisplayPreferences(), p);
            return;
        }

        IBrush rowBrush = new SolidColorBrush(p.TableTextColor);
        IBrush altBrush = new SolidColorBrush(p.TableRowAltColor);
        double rowY = rect.Y + HeaderHeight + 5;
        int rowIndex = 0;
        foreach (string line in node.SectionOneLines)
        {
            if (rowIndex % 2 == 1)
            {
                context.FillRectangle(altBrush, new Rect(rect.X + 1.5, rowY - 1, rect.Width - 3, 21));
            }

            FormattedText txt = CreateText(line, 11, FontWeight.Normal, rowBrush, rect.Width - 20);
            context.DrawText(txt, new Point(rect.X + 10, rowY + 1));
            rowY += 21;
            rowIndex++;
        }
    }

    /// <summary>
    /// 绘制通用多模型连线，自动按语义区分虚线、空心三角继承箭头、聚合/组合菱形及两端基数标注。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="edge">通用连线快照。</param>
    /// <param name="sourceRect">起点矩形。</param>
    /// <param name="targetRect">终点矩形。</param>
    /// <param name="dark">是否暗色模式。</param>
    /// <param name="preferences">当前图纸显示偏好。</param>
    /// <param name="entities">需要避让的实体边界，非 ER 图无需使用。</param>
    /// <param name="printing">打印时隐藏选中状态。</param>
    /// <param name="monochrome">是否使用单色输出。</param>
    private static void DrawGenericEdge(
        DrawingContext context,
        CanvasGenericEdge edge,
        Rect sourceRect,
        Rect targetRect,
        bool dark,
        DiagramDisplayPreferences preferences, (double X, double Y, double W, double H)[]? entities,
        bool printing = false, bool monochrome = false)
    {
        List<Point> points = GetGenericEdgePath(edge, sourceRect, targetRect, preferences, entities);
        if (points.Count < 2)
        {
            return;
        }

        if (edge.SequenceMessageDashed is bool dashed)
        {
            DrawSequenceMessage(context, edge, points, dashed, dark, printing, monochrome);
            return;
        }

        if (edge.ErEndpoints is { } endpoints && preferences.RelationshipNotation == RelationshipNotation.CrowFoot)
        {
            DrawCrowFootRelation(context, points, endpoints, edge.Label, dark, edge.IsSelected && !printing, monochrome);
            return;
        }

        bool isDashed = edge.StyleKind is "BpmResourceFlow" or "BpmMessageFlow" or "BpmExtendedDependency" or "UmlRealization" or "UmlDependency" or "UmlInclude" or "UmlExtend" or "ProjectDependency";
        Color lineColor = monochrome ? Colors.Black : edge.IsSelected && !printing
            ? Color.Parse("#1677FF")
            : edge.StyleKind switch
            {
                "CdmManyToMany" => Color.Parse("#EB2F96"),
                "Inheritance" or "InheritanceLink" or "UmlInheritance" => Color.Parse("#FA8C16"),
                "UmlRealization" or "BpmResourceFlow" => Color.Parse("#13C2C2"),
                "UmlComposition" or "UmlAggregation" => Color.Parse("#722ED1"),
                "BpmFlow" => Color.Parse("#1677FF"),
                _ => dark ? Color.Parse("#94A3B8") : Color.Parse("#5C6B7F")
            };

        DashStyle? dashStyle = isDashed ? new DashStyle([5, 4], 0) : null;
        IPen pen = new Pen(new SolidColorBrush(lineColor), edge.IsSelected && !printing ? 2.4 : 1.6, dashStyle);
        for (int i = 0; i < points.Count - 1; i++)
        {
            context.DrawLine(pen, points[i], points[i + 1]);
        }

        Point endPrev = points[^2];
        Point endPt = points[^1];

        // 依据连线类型绘制不同末端符号
        if (edge.StyleKind is "Inheritance" or "UmlInheritance" or "UmlRealization")
        {
            DrawHollowTriangle(context, endPrev, endPt, lineColor, dark);
        }
        else if (edge.StyleKind is "UmlComposition" or "UmlAggregation")
        {
            DrawDiamondMarker(context, points[1], points[0], lineColor, filled: edge.StyleKind == "UmlComposition", dark);
            DrawArrowHead(context, endPrev, endPt, lineColor);
        }
        else if (edge.StyleKind == "BpmMessageFlow")
        {
            DrawArrowHead(context, endPrev, endPt, lineColor, open: true);
            context.DrawEllipse(dark ? Brushes.Black : Brushes.White, new Pen(new SolidColorBrush(lineColor), 1.4), points[0], 3, 3);
        }
        else if (edge.StyleKind is not ("InheritanceLink" or "UmlUseCaseAssociation" or "BpmConversationLink"))
        {
            DrawArrowHead(context, endPrev, endPt, lineColor, open: edge.StyleKind is "UmlInclude" or "UmlExtend" or "UmlDependency");
        }

        // 绘制起点与终点基数/多重性标签
        IBrush cardBrush = new SolidColorBrush(dark ? Color.Parse("#E2E8F0") : Color.Parse("#334155"));
        if (!string.IsNullOrWhiteSpace(edge.SourceCardinality))
        {
            FormattedText sc = CreateText(edge.SourceCardinality, 10, FontWeight.SemiBold, cardBrush, 42);
            Point p0 = points[0];
            context.DrawText(sc, new Point(p0.X + 4, p0.Y - 14));
        }

        if (!string.IsNullOrWhiteSpace(edge.TargetCardinality))
        {
            FormattedText tc = CreateText(edge.TargetCardinality, 10, FontWeight.SemiBold, cardBrush, 42);
            Point pEnd = points[^1];
            context.DrawText(tc, new Point(pEnd.X - tc.Width - 6, pEnd.Y - 14));
        }

        // 绘制中点关系/条件标签徽章
        if (!string.IsNullOrWhiteSpace(edge.Label))
        {
            Point mid = ComputeMidPoint(points);
            DrawEdgeLabelPill(context, mid, edge.Label, edge.IsSelected && !printing, dark);
        }
    }

    /// <summary>
    /// 根据主题色板绘制 CAD 精密主/次制图网格线或现代点阵网格。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="palette">当前生效的主题色板。</param>
    private void DrawBackgroundGrid(DrawingContext context, WorkbenchThemePalette palette)
    {
        double step = GridSpacing * DiagramViewport.NormalizeZoom(ZoomLevel);
        if (step < 10)
        {
            return;
        }

        double offsetX = ((_panX % step) + step) % step;
        double offsetY = ((_panY % step) + step) % step;

        if (palette.UseDraftingGridLines)
        {
            IPen minorPen = new Pen(new SolidColorBrush(palette.GridMinorColor), 0.75);
            IPen majorPen = new Pen(new SolidColorBrush(palette.GridMajorColor), 1.05);

            // 计算每条网格线对应的世界格索引，确保每 5 格绘制加粗主制图线
            long firstIndexX = (long)Math.Ceiling(-_panX / step);
            for (double x = offsetX; x < Bounds.Width; x += step, firstIndexX++)
            {
                bool isMajor = firstIndexX % 5 == 0;
                context.DrawLine(isMajor ? majorPen : minorPen, new Point(x, 0), new Point(x, Bounds.Height));
            }

            long firstIndexY = (long)Math.Ceiling(-_panY / step);
            for (double y = offsetY; y < Bounds.Height; y += step, firstIndexY++)
            {
                bool isMajor = firstIndexY % 5 == 0;
                context.DrawLine(isMajor ? majorPen : minorPen, new Point(0, y), new Point(Bounds.Width, y));
            }

            return;
        }

        IBrush dotBrush = new SolidColorBrush(palette.GridMinorColor);
        for (double x = offsetX; x < Bounds.Width; x += step)
        {
            for (double y = offsetY; y < Bounds.Height; y += step)
            {
                context.FillRectangle(dotBrush, new Rect(x - 0.8, y - 0.8, 1.6, 1.6));
            }
        }
    }

    /// <summary>
    /// 绘制 PDM 物理表卡片（支持风格 C 工程蓝灰表头、斑马纹列行、PK/FK 实心徽章与悬停光晕）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">表节点快照。</param>
    /// <param name="dark">是否暗色模式。</param>
    /// <param name="palette">可选主题语义色板。</param>
    /// <param name="isHovered">当前指针是否悬停在该表卡片上。</param>
    private static void DrawTableNode(
        DrawingContext context,
        CanvasTableNode node,
        bool dark,
        WorkbenchThemePalette? palette = null,
        bool isHovered = false)
    {
        WorkbenchThemePalette p = palette ?? (dark ? WorkbenchThemeCatalog.ObsidianDark : WorkbenchThemeCatalog.ClassicCad);
        Rect rect = ComputeTableRect(node);
        Color accent = TryParseColor(node.AccentColor, p.SelectionColor);
        double radius = p.CardCornerRadius;

        // 柔和投影（CAD 风格下采用更紧凑克制的工程阴影）
        byte shadowAlpha = p.IsDark ? (byte)95 : (p.UseDraftingGridLines ? (byte)20 : (byte)28);
        context.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(shadowAlpha, 15, 23, 42)),
            null,
            new Rect(rect.X + 2, rect.Y + 3, rect.Width, rect.Height),
            radius,
            radius);

        if (node.IsSelected)
        {
            context.DrawRectangle(
                null,
                new Pen(new SolidColorBrush(Color.FromArgb(150, p.SelectionColor.R, p.SelectionColor.G, p.SelectionColor.B)), 3.0),
                rect.Inflate(3.0),
                radius + 2,
                radius + 2);
        }
        else if (isHovered)
        {
            context.DrawRectangle(
                null,
                new Pen(new SolidColorBrush(Color.FromArgb(140, p.HoverColor.R, p.HoverColor.G, p.HoverColor.B)), 2.2),
                rect.Inflate(2.0),
                radius + 1,
                radius + 1);
        }

        Color borderColor = node.IsSelected
            ? p.SelectionColor
            : (isHovered ? p.HoverColor : p.TableBorderColor);
        IBrush cardBg = new SolidColorBrush(p.TableBgColor);
        IPen cardBorder = new Pen(new SolidColorBrush(borderColor), node.IsSelected ? 2.0 : (isHovered ? 1.6 : 1.35));
        context.DrawRectangle(cardBg, cardBorder, rect, radius, radius);

        // 表头色带：与表强调色柔化融合，还原经典 CAD 风格钢蓝/鼠尾草/暖沙表头区分
        double innerRadius = Math.Max(0, radius - 0.5);
        Color headerTint = BlendColors(p.TableHeaderBgColor, accent, p.IsDark ? 0.16 : 0.22);
        context.DrawRectangle(
            new SolidColorBrush(headerTint),
            null,
            new Rect(rect.X + 1, rect.Y + 1, rect.Width - 2, HeaderHeight),
            innerRadius,
            innerRadius);

        IBrush titleBrush = new SolidColorBrush(p.TableHeaderFgColor);
        IBrush subTitleBrush = new SolidColorBrush(p.TableMutedTextColor);

        FormattedText titleText = CreateText(node.DisplayName, 12.5, FontWeight.Bold, titleBrush, rect.Width - 18);
        context.DrawText(titleText, new Point(rect.Center.X - titleText.Width / 2, rect.Y + 7));

        FormattedText subText = CreateText(node.QualifiedCode, 10, FontWeight.Normal, subTitleBrush, rect.Width - 18);
        context.DrawText(subText, new Point(rect.Center.X - subText.Width / 2, rect.Y + 25));

        context.DrawLine(
            new Pen(new SolidColorBrush(p.TableBorderColor), 1.0),
            new Point(rect.X, rect.Y + HeaderHeight),
            new Point(rect.Right, rect.Y + HeaderHeight));

        IBrush colNameBrush = new SolidColorBrush(p.TableTextColor);
        IBrush colTypeBrush = new SolidColorBrush(p.TableMutedTextColor);
        IBrush altRowBrush = new SolidColorBrush(p.TableRowAltColor);
        IBrush fkTextBrush = new SolidColorBrush(p.FkBadgeColor);
        IBrush nnBrush = new SolidColorBrush(Color.Parse("#DC2626"));

        double rowY = rect.Y + HeaderHeight + 4;
        int rowIndex = 0;
        foreach (CanvasColumnRow row in node.Columns)
        {
            if (rowIndex % 2 == 1)
            {
                context.FillRectangle(altRowBrush, new Rect(rect.X + 1.5, rowY - 1, rect.Width - 3, RowHeight));
            }

            double xCursor = rect.X + 8;
            if (row.IsPrimaryKey)
            {
                DrawGoldenKeyIcon(context, new Point(xCursor + 1, rowY + 4), p.PkBadgeColor);
                xCursor += 18;
                if (row.IsForeignKey)
                {
                    context.DrawText(CreateText("FK", 9, FontWeight.Bold, fkTextBrush, 18), new Point(xCursor, rowY + 3));
                    xCursor += 17;
                }
            }
            else if (row.IsForeignKey)
            {
                context.DrawText(CreateText("FK", 9.5, FontWeight.Bold, fkTextBrush, 20), new Point(xCursor, rowY + 3));
                xCursor += 20;
            }
            else
            {
                xCursor += 18;
            }

            double maxNameWidth = Math.Max(60, rect.Width * 0.50 - (xCursor - rect.X));
            context.DrawText(CreateText(row.Code, 11.5, row.IsPrimaryKey ? FontWeight.SemiBold : FontWeight.Normal, colNameBrush, maxNameWidth), new Point(xCursor, rowY + 1));

            string rightText = row.IsNotNull ? $"{row.TypeSummary} *" : row.TypeSummary;
            FormattedText typeText = CreateText(rightText, 10.5, FontWeight.Normal, colTypeBrush, rect.Width * 0.44);
            double typeX = Math.Max(rect.X + rect.Width * 0.54, rect.Right - typeText.Width - 9);
            context.DrawText(typeText, new Point(typeX, rowY + 2));

            if (row.IsNotNull && !row.IsPrimaryKey)
            {
                context.FillRectangle(nnBrush, new Rect(rect.X + 3.5, rowY + 8, 2.8, 2.8));
            }

            rowY += RowHeight;
            rowIndex++;
        }
    }

    /// <summary>
    /// 绘制精密矢量金色主键图标（圆环 + 钥匙柄 + 双齿），还原风格 C 经典工程建模观感。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="origin">图标左上角坐标。</param>
    /// <param name="keyColor">主键钥匙主色。</param>
    private static void DrawGoldenKeyIcon(DrawingContext context, Point origin, Color keyColor)
    {
        IPen pen = new Pen(new SolidColorBrush(keyColor), 1.45);
        IBrush fill = new SolidColorBrush(Color.FromArgb(65, keyColor.R, keyColor.G, keyColor.B));
        context.DrawEllipse(fill, pen, new Point(origin.X + 4.0, origin.Y + 5.0), 3.1, 3.1);
        context.DrawLine(pen, new Point(origin.X + 7.0, origin.Y + 5.0), new Point(origin.X + 13.5, origin.Y + 5.0));
        context.DrawLine(pen, new Point(origin.X + 10.5, origin.Y + 5.0), new Point(origin.X + 10.5, origin.Y + 8.0));
        context.DrawLine(pen, new Point(origin.X + 13.0, origin.Y + 5.0), new Point(origin.X + 13.0, origin.Y + 7.5));
    }

    /// <summary>按权重柔化混合两种颜色（用于为不同领域表头生成协调的 CAD 浅色色带）。</summary>
    /// <param name="baseColor">基础底色。</param>
    /// <param name="tintColor">领域强调色。</param>
    /// <param name="amount">强调色占比（0~1）。</param>
    /// <returns>混合后的颜色。</returns>
    private static Color BlendColors(Color baseColor, Color tintColor, double amount)
    {
        double inv = 1.0 - amount;
        return Color.FromArgb(
            255,
            (byte)Math.Clamp(baseColor.R * inv + tintColor.R * amount, 0, 255),
            (byte)Math.Clamp(baseColor.G * inv + tintColor.G * amount, 0, 255),
            (byte)Math.Clamp(baseColor.B * inv + tintColor.B * amount, 0, 255));
    }

    /// <summary>
    /// 绘制 PDM 外键正交折线与标签（支持选中与悬停实体联动高亮）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="edge">外键连线快照。</param>
    /// <param name="sourceRect">子表矩形。</param>
    /// <param name="targetRect">父表矩形。</param>
    /// <param name="dark">是否暗色模式。</param>
    /// <param name="preferences">图纸走线与基数记法设置。</param>
    /// <param name="entities">与当前帧的命中和手柄一致的遮挡区域。</param>
    /// <param name="preview">可选转折点拖拽预览。</param>
    /// <param name="palette">可选主题语义色板。</param>
    /// <param name="isHoverConnected">连线端点是否处于指针悬停高亮状态。</param>
    /// <param name="monochrome">是否按黑白打印样式绘制。</param>
    /// <param name="printing">打印时不绘制交互高亮。</param>
    private static void DrawForeignKeyEdge(
        DrawingContext context,
        CanvasForeignKeyEdge edge,
        Rect sourceRect,
        Rect targetRect,
        bool dark,
        DiagramDisplayPreferences? preferences,
        (double X, double Y, double W, double H)[] entities,
        IReadOnlyList<DiagramPoint>? preview = null,
        WorkbenchThemePalette? palette = null,
        bool isHoverConnected = false,
        bool monochrome = false,
        bool printing = false)
    {
        WorkbenchThemePalette p = palette ?? (dark ? WorkbenchThemeCatalog.ObsidianDark : WorkbenchThemeCatalog.ClassicCad);
        List<Point> points = GetEdgePath(edge, sourceRect, targetRect, preview ?? edge.BendPoints, preferences, entities);
        if (points.Count < 2)
        {
            return;
        }

        if (edge.ErEndpoints is { } endpoints && (preferences?.RelationshipNotation ?? RelationshipNotation.CrowFoot) == RelationshipNotation.CrowFoot)
        {
            DrawCrowFootRelation(context, points, endpoints, edge.Label, dark, !printing && (edge.IsSelected || isHoverConnected), monochrome);
            return;
        }

        Color lineColor = monochrome ? Colors.Black : edge.IsSelected && !printing
            ? p.SelectionColor
            : isHoverConnected
                ? p.HoverColor
                : edge.IsComposite ? p.EdgeCompositeColor : p.EdgeColor;

        double thickness = edge.IsSelected && !printing ? 2.4 : (isHoverConnected ? 2.1 : 1.5);
        IPen linePen = new Pen(new SolidColorBrush(lineColor), thickness);
        for (int i = 0; i < points.Count - 1; i++)
        {
            context.DrawLine(linePen, points[i], points[i + 1]);
        }

        DrawArrowHead(context, points[^2], points[^1], lineColor);
        context.DrawEllipse(new SolidColorBrush(lineColor), null, points[0], 3.5, 3.5);

        if (!string.IsNullOrWhiteSpace(edge.Label))
        {
            DrawEdgeLabelPill(context, ComputeMidPoint(points), edge.Label, !printing && (edge.IsSelected || isHoverConnected), dark);
        }
    }

    /// <summary>
    /// 绘制连线中点带背景胶囊的标签文字。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="mid">中点位置。</param>
    /// <param name="label">标签文本。</param>
    /// <param name="isSelected">是否高亮选中。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawEdgeLabelPill(DrawingContext context, Point mid, string label, bool isSelected, bool dark)
    {
        FormattedText labelText = CreateText(
            label,
            10,
            isSelected ? FontWeight.SemiBold : FontWeight.Normal,
            new SolidColorBrush(isSelected ? Color.Parse("#1677FF") : (dark ? Color.Parse("#CBD5E1") : Color.Parse("#334155"))),
            180);

        Rect pillRect = new(mid.X - labelText.Width / 2 - 5, mid.Y - labelText.Height / 2 - 2, labelText.Width + 10, labelText.Height + 4);
        IBrush pillBg = new SolidColorBrush(dark ? Color.FromArgb(228, 28, 34, 46) : Color.FromArgb(238, 255, 255, 255));
        IPen pillBorder = new Pen(new SolidColorBrush(dark ? Color.Parse("#3A4356") : Color.Parse("#D0D7E2")), 0.8);
        context.DrawRectangle(pillBg, pillBorder, pillRect, 4, 4);
        context.DrawText(labelText, new Point(pillRect.X + 5, pillRect.Y + 2));
    }

    /// <summary>
    /// 绘制方向箭头；UML 用例依赖使用开放箭头。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="from">起点。</param>
    /// <param name="to">终点。</param>
    /// <param name="color">箭头颜色。</param>
    /// <param name="open">是否仅绘制箭头的两个分支。</param>
    /// <param name="scale">箭头的比例，用于较大的原生时序图坐标。</param>
    private static void DrawArrowHead(DrawingContext context, Point from, Point to, Color color, bool open = false, double scale = 1)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.001)
        {
            return;
        }

        double ux = dx / length;
        double uy = dy / length;
        double px = -uy;
        double py = ux;
        var a = new Point(to.X - ux * 9 * scale + px * 4.5 * scale, to.Y - uy * 9 * scale + py * 4.5 * scale);
        var b = new Point(to.X - ux * 9 * scale - px * 4.5 * scale, to.Y - uy * 9 * scale - py * 4.5 * scale);

        if (open)
        {
            var pen = new Pen(new SolidColorBrush(color), 1.6 * scale);
            context.DrawLine(pen, a, to);
            context.DrawLine(pen, to, b);
            return;
        }

        StreamGeometry geometry = new();
        using (StreamGeometryContext geo = geometry.Open())
        {
            geo.BeginFigure(to, isFilled: true);
            geo.LineTo(a);
            geo.LineTo(b);
            geo.EndFigure(isClosed: true);
        }

        context.DrawGeometry(new SolidColorBrush(color), null, geometry);
    }

    /// <summary>
    /// 绘制 UML/CDM 继承与接口实现专用的空心三角箭头。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="from">起点。</param>
    /// <param name="to">终点。</param>
    /// <param name="color">描边颜色。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawHollowTriangle(DrawingContext context, Point from, Point to, Color color, bool dark)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.001)
        {
            return;
        }

        double ux = dx / length;
        double uy = dy / length;
        double px = -uy;
        double py = ux;

        StreamGeometry geometry = new();
        using (StreamGeometryContext geo = geometry.Open())
        {
            geo.BeginFigure(to, isFilled: true);
            geo.LineTo(new Point(to.X - ux * 12 + px * 6, to.Y - uy * 12 + py * 6));
            geo.LineTo(new Point(to.X - ux * 12 - px * 6, to.Y - uy * 12 - py * 6));
            geo.EndFigure(isClosed: true);
        }

        IBrush fill = new SolidColorBrush(dark ? Color.Parse("#14171F") : Color.Parse("#FFFFFF"));
        context.DrawGeometry(fill, new Pen(new SolidColorBrush(color), 1.8), geometry);
    }

    /// <summary>
    /// 绘制 UML 聚合（空心菱形）或组合（实心菱形）起点标记。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="from">连线第二点。</param>
    /// <param name="to">连线起点。</param>
    /// <param name="color">颜色。</param>
    /// <param name="filled">是否实心填充。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawDiamondMarker(DrawingContext context, Point from, Point to, Color color, bool filled, bool dark)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 0.001)
        {
            return;
        }

        double ux = dx / length;
        double uy = dy / length;
        double px = -uy;
        double py = ux;

        Point mid = new(to.X - ux * 7, to.Y - uy * 7);
        Point back = new(to.X - ux * 14, to.Y - uy * 14);
        StreamGeometry geometry = new();
        using (StreamGeometryContext geo = geometry.Open())
        {
            geo.BeginFigure(to, isFilled: true);
            geo.LineTo(new Point(mid.X + px * 5, mid.Y + py * 5));
            geo.LineTo(back);
            geo.LineTo(new Point(mid.X - px * 5, mid.Y - py * 5));
            geo.EndFigure(isClosed: true);
        }

        IBrush fill = filled
            ? new SolidColorBrush(color)
            : new SolidColorBrush(dark ? Color.Parse("#14171F") : Color.Parse("#FFFFFF"));
        context.DrawGeometry(fill, new Pen(new SolidColorBrush(color), 1.6), geometry);
    }

    /// <summary>
    /// 根据手工或 PDM 导入保留的起点/终点锚点与中间转折点构造折线路径。
    /// </summary>
    /// <param name="sr">源表矩形。</param>
    /// <param name="tr">目标表矩形。</param>
    /// <param name="bendPoints">中间转折点序列。</param>
    /// <param name="sourceAnchor">可选精确起点锚点。</param>
    /// <param name="targetAnchor">可选精确终点锚点。</param>
    /// <returns>完整折线顶点。</returns>
    private static List<Point> BuildRoutedPath(
        Rect sr,
        Rect tr,
        IReadOnlyList<DiagramPoint> bendPoints,
        DiagramPoint? sourceAnchor = null,
        DiagramPoint? targetAnchor = null)
    {
        List<Point> pts = [sourceAnchor is not null ? new Point(sourceAnchor.X, sourceAnchor.Y) : sr.Center];
        foreach (DiagramPoint bp in bendPoints)
        {
            pts.Add(new Point(bp.X, bp.Y));
        }

        pts.Add(targetAnchor is not null ? new Point(targetAnchor.X, targetAnchor.Y) : tr.Center);
        return pts;
    }

    /// <summary>
    /// 计算非 ER 图元的正交折线路径（包含双向连线防重叠与自引用环路）。
    /// </summary>
    /// <param name="sr">源矩形。</param>
    /// <param name="tr">目标矩形。</param>
    /// <param name="sourceId">源符号标识。</param>
    /// <param name="targetId">目标符号标识。</param>
    /// <returns>折线顶点序列。</returns>
    private static List<Point> ComputeOrthogonalPath(Rect sr, Rect tr, string sourceId, string targetId)
    {
        if (string.Equals(sourceId, targetId, StringComparison.Ordinal))
        {
            return
            [
                new Point(sr.Right, sr.Y + 24),
                new Point(sr.Right + 32, sr.Y + 24),
                new Point(sr.Right + 32, sr.Bottom - 20),
                new Point(sr.Right, sr.Bottom - 20)
            ];
        }

        double pairOffset = string.CompareOrdinal(sourceId, targetId) < 0 ? -10 : 10;
        if (Math.Abs(tr.Center.X - sr.Center.X) >= Math.Abs(tr.Center.Y - sr.Center.Y))
        {
            bool targetIsRight = tr.Center.X >= sr.Center.X;
            Point start = new(targetIsRight ? sr.Right : sr.Left, sr.Center.Y + pairOffset);
            Point end = new(targetIsRight ? tr.Left : tr.Right, tr.Center.Y + pairOffset);
            double midX = (start.X + end.X) / 2.0 + pairOffset * 0.5;
            return [start, new Point(midX, start.Y), new Point(midX, end.Y), end];
        }
        else
        {
            bool targetIsBelow = tr.Center.Y >= sr.Center.Y;
            Point start = new(sr.Center.X + pairOffset, targetIsBelow ? sr.Bottom : sr.Top);
            Point end = new(tr.Center.X + pairOffset, targetIsBelow ? tr.Top : tr.Bottom);
            double midY = (start.Y + end.Y) / 2.0 + pairOffset * 0.5;
            return [start, new Point(start.X, midY), new Point(end.X, midY), end];
        }
    }

    /// <summary>
    /// 检测世界坐标是否命中 PDM 外键连线或任意通用模型连线。
    /// </summary>
    /// <param name="worldPos">点击世界坐标。</param>
    /// <returns>命中的连线图符标识或 <c>null</c>。</returns>
    private string? HitTestAnyEdge(Point worldPos)
    {
        Dictionary<string, Rect> rects = new(StringComparer.Ordinal);
        foreach (CanvasTableNode t in Nodes ?? [])
        {
            rects[t.SymbolId] = ComputeTableRect(t);
        }

        foreach (CanvasShapeNode s in ShapeNodes ?? [])
        {
            rects[s.SymbolId] = ComputeShapeRect(s);
        }

        var entities = EntityBounds(Nodes, ShapeNodes, Annotations);
        foreach (CanvasForeignKeyEdge fk in Edges ?? [])
        {
            if (rects.TryGetValue(fk.SourceSymbolId, out Rect sr) && rects.TryGetValue(fk.TargetSymbolId, out Rect tr))
            {
                List<Point> pts = GetEdgePath(fk, sr, tr, PreviewPoints(fk), DisplayPreferences, entities);
                if (fk.ErEndpoints.HasValue && DisplayPreferences?.RelationshipNotation != RelationshipNotation.Arrow &&
                    HitRelationLabel(pts, fk.Label, worldPos)) return fk.SymbolId;
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    if (DistancePointToSegment(worldPos, pts[i], pts[i + 1]) <= 8.0)
                    {
                        return fk.SymbolId;
                    }
                }
            }
        }

        foreach (CanvasGenericEdge ge in GenericEdges ?? [])
        {
            if (rects.TryGetValue(ge.SourceSymbolId, out Rect sr) && rects.TryGetValue(ge.TargetSymbolId, out Rect tr))
            {
                List<Point> pts = GetGenericEdgePath(ge, sr, tr, DisplayPreferences, entities);
                if (ge.ErEndpoints.HasValue && DisplayPreferences?.RelationshipNotation != RelationshipNotation.Arrow &&
                    HitRelationLabel(pts, ge.Label, worldPos)) return EdgeTarget(ge);
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    if (DistancePointToSegment(worldPos, pts[i], pts[i + 1]) <= 8.0)
                    {
                        return EdgeTarget(ge);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 计算物理表节点的自适应外包矩形。
    /// </summary>
    /// <param name="node">表节点。</param>
    /// <returns>外包矩形。</returns>
    private static Rect ComputeTableRect(CanvasTableNode node)
    {
        var size = TableSymbol.DisplaySize(node.Width, node.Height, node.Columns.Count);
        return new Rect(node.X, node.Y, size.Width, size.Height);
    }

    /// <summary>
    /// 计算通用模型节点的自适应外包矩形。
    /// </summary>
    /// <param name="node">通用节点。</param>
    /// <returns>外包矩形。</returns>
    private static Rect ComputeShapeRect(CanvasShapeNode node)
    {
        if (node.Kind is DiagramSymbolKind.BpmVariable or DiagramSymbolKind.BpmBoundaryEvent or DiagramSymbolKind.BpmMessageFormat
            or DiagramSymbolKind.BpmChoreographyTask or DiagramSymbolKind.BpmConversationNode or DiagramSymbolKind.BpmProcessShortcut
            or DiagramSymbolKind.BpmParticipant or DiagramSymbolKind.BpmLaneGroup or DiagramSymbolKind.BpmFileObject or DiagramSymbolKind.BpmExtendedObject
            or DiagramSymbolKind.BpmStart or DiagramSymbolKind.BpmEnd or DiagramSymbolKind.BpmDecision
            or DiagramSymbolKind.BpmSynchronization or DiagramSymbolKind.BpmProcess or DiagramSymbolKind.BpmSubProcess
            or DiagramSymbolKind.BpmResource or DiagramSymbolKind.InheritanceHub
            or DiagramSymbolKind.UmlActor or DiagramSymbolKind.UmlUseCase or DiagramSymbolKind.UmlLifeline
            or DiagramSymbolKind.UmlInitialState or DiagramSymbolKind.UmlFinalState or DiagramSymbolKind.UmlState
            or DiagramSymbolKind.UmlActivityAction or DiagramSymbolKind.UmlComponent or DiagramSymbolKind.UmlNode
            or DiagramSymbolKind.DmmSource or DiagramSymbolKind.DmmTransform or DiagramSymbolKind.DmmTarget or DiagramSymbolKind.DmmObject
            or DiagramSymbolKind.EamNode or DiagramSymbolKind.XsmAny or DiagramSymbolKind.XsmElement or DiagramSymbolKind.XsmComplexType
            or DiagramSymbolKind.XsmAttribute or DiagramSymbolKind.XsmAttributeGroup or DiagramSymbolKind.XsmGroup
            or DiagramSymbolKind.XsmGroupParticle or DiagramSymbolKind.XsmSimpleType)
        {
            return new Rect(node.X, node.Y, node.Width, node.Height);
        }

        double minHeight = node.Kind == DiagramSymbolKind.UmlClassifier
            ? 74 + (node.SectionOneLines.Count + node.SectionTwoLines.Count) * 20
            : HeaderHeight + 14 + Math.Max(1, node.EntityAttributeRows?.Count ?? node.SectionOneLines.Count) * EntityRowHeight;
        return new Rect(node.X, node.Y, Math.Max(180, node.Width), Math.Max(node.Height, minHeight));
    }

    /// <summary>
    /// 计算自由符号或批注的外包矩形。
    /// </summary>
    /// <param name="annotation">批注渲染项。</param>
    /// <returns>外包矩形。</returns>
    private static Rect ComputeAnnotationRect(CanvasAnnotationItem annotation)
    {
        return new Rect(annotation.X, annotation.Y, Math.Max(40, annotation.Width), Math.Max(28, annotation.Height));
    }

    /// <summary>线形批注按实际绘制路径拾取，避免矩形包围盒遮住附近的连线。</summary>
    private static bool HitAnnotation(CanvasAnnotationItem annotation, Point point)
    {
        var rect = ComputeAnnotationRect(annotation);
        var start = rect.BottomLeft;
        bool Near(Point a, Point b) => DistancePointToSegment(point, a, b) <= 8;
        switch (annotation.Kind)
        {
            case DiagramAnnotationKind.Line:
                return Near(start, rect.TopRight);
            case DiagramAnnotationKind.Polyline:
                Point a = new(rect.Left + rect.Width * 0.32, rect.Top + rect.Height * 0.2);
                Point b = new(rect.Left + rect.Width * 0.65, rect.Top + rect.Height * 0.72);
                return Near(start, a) || Near(a, b) || Near(b, rect.TopRight);
            case DiagramAnnotationKind.Arc:
                Point previous = start;
                for (int step = 1; step <= 32; step++)
                {
                    double t = step / 32.0, u = 1 - t;
                    Point current = new(rect.Left + rect.Width * (0.5 * t * u + t * t),
                        rect.Top + rect.Height * (u * u + 0.2 * t * t));
                    if (Near(previous, current)) return true;
                    previous = current;
                }
                return false;
            default:
                return rect.Contains(point);
        }
    }

    /// <summary>
    /// 判断指定自由符号类别是否属于置于底层绘制的分组容器（PackageBox / ArchitectureArea）。
    /// </summary>
    /// <param name="kind">自由符号类别。</param>
    /// <returns>若应置于底层则返回 <c>true</c>。</returns>
    private static bool IsBackgroundAnnotation(DiagramAnnotationKind kind)
    {
        return kind is DiagramAnnotationKind.ArchitectureArea or DiagramAnnotationKind.PackageBox;
    }

    /// <summary>
    /// 根据当前激活工具更新鼠标指针形态（指针、抓手、十字放置/连线光标）。
    /// </summary>
    private void UpdateCursorForActiveTool()
    {
        if (_isSpacePanning || ActiveTool == CanvasToolMode.Grabber)
        {
            Cursor = new Cursor(StandardCursorType.Hand);
        }
        else if (IsPlacementTool(ActiveTool) || IsConnectionTool(ActiveTool) || ActiveTool is CanvasToolMode.ZoomBox or CanvasToolMode.ZoomIn or CanvasToolMode.ZoomOut or CanvasToolMode.Delete)
        {
            Cursor = new Cursor(StandardCursorType.Cross);
        }
        else
        {
            Cursor = new Cursor(StandardCursorType.Arrow);
        }
    }

    /// <summary>
    /// 判断给定工具是否属于画布点击落放类工具。
    /// </summary>
    /// <param name="tool">工具模式。</param>
    /// <returns>属于放置工具返回 <c>true</c>。</returns>
    private static bool IsPlacementTool(CanvasToolMode tool)
    {
        return tool is CanvasToolMode.PlaceTable or CanvasToolMode.PlaceAuditTable or CanvasToolMode.PlaceView or CanvasToolMode.PlaceProcedure
            or CanvasToolMode.PlacePackage or CanvasToolMode.PlaceArea or CanvasToolMode.PlaceNote or CanvasToolMode.PlaceTitle
            or CanvasToolMode.PlaceText or CanvasToolMode.PlaceFileObject or CanvasToolMode.PlaceRect or CanvasToolMode.PlaceRoundedRect
            or CanvasToolMode.PlaceEllipse or CanvasToolMode.PlaceLine or CanvasToolMode.PlaceArc or CanvasToolMode.PlacePolyline
            or CanvasToolMode.PlaceCdmEntity or CanvasToolMode.PlaceCdmInheritance or CanvasToolMode.PlaceLdmEntity
            or CanvasToolMode.PlaceBpmLane or CanvasToolMode.PlaceBpmStart or CanvasToolMode.PlaceBpmProcess or CanvasToolMode.PlaceBpmSubProcess
            or CanvasToolMode.PlaceBpmDecision or CanvasToolMode.PlaceBpmSync or CanvasToolMode.PlaceBpmResource or CanvasToolMode.PlaceBpmEnd
            or CanvasToolMode.PlaceBpmVariable or CanvasToolMode.PlaceBpmFileObject or CanvasToolMode.PlaceBpmExtendedObject
            or CanvasToolMode.PlaceBpmMessageFormat or CanvasToolMode.PlaceBpmConversation
            or CanvasToolMode.PlaceBpmChoreography or CanvasToolMode.PlaceBpmParticipant or CanvasToolMode.PlaceBpmBoundaryEvent or CanvasToolMode.PlaceBpmShortcut
            or CanvasToolMode.PlaceOomClass or CanvasToolMode.PlaceOomInterface or CanvasToolMode.PlaceOomAbstract or CanvasToolMode.PlaceOomEnum
            or CanvasToolMode.PlaceUmlActor or CanvasToolMode.PlaceUmlUseCase or CanvasToolMode.PlaceUmlLifeline
            or CanvasToolMode.PlaceUmlState or CanvasToolMode.PlaceUmlInitial or CanvasToolMode.PlaceUmlFinal
            or CanvasToolMode.PlaceXsmElement or CanvasToolMode.PlaceXsmComplexType or CanvasToolMode.PlaceEamNode
            or CanvasToolMode.PlaceUmlActivity or CanvasToolMode.PlaceUmlComponent or CanvasToolMode.PlaceUmlNode
            or CanvasToolMode.PlaceDmmSource or CanvasToolMode.PlaceDmmTransform or CanvasToolMode.PlaceDmmTarget;
    }

    /// <summary>
    /// 判断给定工具是否属于画布拖拽橡皮筋连线类工具。
    /// </summary>
    /// <param name="tool">工具模式。</param>
    /// <returns>属于连线工具返回 <c>true</c>。</returns>
    private static bool IsConnectionTool(CanvasToolMode tool)
    {
        return tool is CanvasToolMode.ConnectReference or CanvasToolMode.ConnectNoteLink
            or CanvasToolMode.ConnectCdmRel or CanvasToolMode.ConnectCdmM2N or CanvasToolMode.ConnectCdmInheritance
            or CanvasToolMode.ConnectLdmRel or CanvasToolMode.ConnectLdmInheritance
            or CanvasToolMode.ConnectBpmFlow or CanvasToolMode.ConnectBpmResourceFlow
            or CanvasToolMode.ConnectBpmMessageFlow or CanvasToolMode.ConnectBpmConversation or CanvasToolMode.ConnectBpmExtendedDependency
            or CanvasToolMode.ConnectOomInheritance or CanvasToolMode.ConnectOomRealization
            or CanvasToolMode.ConnectOomComposition or CanvasToolMode.ConnectOomAggregation
            or CanvasToolMode.ConnectOomAssociation or CanvasToolMode.ConnectOomDependency
            or CanvasToolMode.ConnectGeneric or CanvasToolMode.ConnectUmlInclude or CanvasToolMode.ConnectUmlExtend;
    }

    /// <summary>
    /// 取消当前正在进行中的所有临时交互手势（连线、缩放、拖拽、拉框）。
    /// </summary>
    private void CancelActiveInteractiveGestures(bool restorePreview = true)
    {
        _columnDrag = null;
        _endpointDrag = null;
        ClearBendPreview();
        if (restorePreview)
        {
            if (_resizingSymbolId is { } resized) ApplyLocalSymbolRect(resized, _resizeOriginalRect);
            foreach (var (id, origin) in _dragOrigins) ApplyLocalSymbolPosition(id, origin.X, origin.Y);
        }
        _connectSourceId = null;
        _connectHoverTargetId = null;
        _resizingSymbolId = null;
        _resizeHandleIndex = -1;
        _isDraggingSelection = false;
        _dragOrigins.Clear();
        _isMarqueeSelecting = false;
        _isZoomBoxing = false;
        _isPanning = false;
        _snapGuideX = null;
        _snapGuideY = null;
    }

    /// <summary>
    /// 以指定屏幕点为锚点按倍率缩放画布。
    /// </summary>
    /// <param name="screenPos">屏幕坐标点。</param>
    /// <param name="factor">倍率因子。</param>
    private void ApplyZoomAtScreenPoint(Point screenPos, double factor)
    {
        DiagramViewport view = CurrentNavigation.Viewport;
        CurrentNavigation.MoveTo(view.ZoomAt(view.Zoom * factor, screenPos));
    }

    /// <summary>
    /// 单选指定符号并同步通知 ViewModel。
    /// </summary>
    /// <param name="symbolId">符号或批注稳定标识。</param>
    private void SelectSingleSymbol(string symbolId)
    {
        _multiSelectedIds.Clear();
        _multiSelectedIds.Add(symbolId);
        NotifyMultiSelectChanged();
        if (SelectSymbolCommand?.CanExecute(symbolId) == true)
        {
            SelectSymbolCommand.Execute(symbolId);
        }
    }

    /// <summary>
    /// 通知绑定 ViewModel 当前多选符号标识列表。
    /// </summary>
    private void NotifyMultiSelectChanged()
    {
        IReadOnlyList<string> snapshot = _multiSelectedIds.ToList();
        if (MultiSelectChangedCommand?.CanExecute(snapshot) == true)
        {
            MultiSelectChangedCommand.Execute(snapshot);
        }
    }

    /// <summary>
    /// 开启当前选中集合（单个或多个）的拖拽起点快照。
    /// </summary>
    /// <param name="worldStart">拖拽起始世界坐标。</param>
    private void BeginDragSelection(Point worldStart)
    {
        _dragOrigins.Clear();
        foreach (string id in _multiSelectedIds)
        {
            if (TryGetSymbolRect(id, out Rect rect))
            {
                _dragOrigins[id] = (rect.X, rect.Y);
            }
        }

        _dragPointerStartWorld = worldStart;
        _isDraggingSelection = _dragOrigins.Count > 0;
    }

    /// <summary>
    /// 按绘制叠放顺序自顶向下命中测试任意图元或自由批注。
    /// </summary>
    /// <param name="worldPos">点击世界坐标。</param>
    /// <returns>命中的最顶层符号稳定标识，未命中返回 <c>null</c>。</returns>
    private string? HitTestTopmostSymbolOrAnnotation(Point worldPos)
    {
        IReadOnlyList<CanvasAnnotationItem> annotations = Annotations ?? [];
        for (int i = annotations.Count - 1; i >= 0; i--)
        {
            if (!IsBackgroundAnnotation(annotations[i].Kind) && HitAnnotation(annotations[i], worldPos))
            {
                return annotations[i].AnnotationId;
            }
        }

        IReadOnlyList<CanvasShapeNode> shapes = ShapeNodes ?? [];
        for (int i = shapes.Count - 1; i >= 0; i--)
        {
            if (!IsBpmContainer(shapes[i].Kind) && ComputeShapeRect(shapes[i]).Contains(worldPos))
            {
                return shapes[i].SymbolId;
            }
        }

        foreach (var container in shapes.Reverse().Where(n => n.Kind == DiagramSymbolKind.BpmParticipant))
        {
            var bounds = ComputeShapeRect(container);
            if (bounds.Contains(worldPos) && (worldPos.X <= bounds.X + Math.Min(30, bounds.Width / 4) || !bounds.Deflate(3).Contains(worldPos)))
                return container.SymbolId;
        }
        IReadOnlyList<CanvasTableNode> tables = Nodes ?? [];
        for (int i = tables.Count - 1; i >= 0; i--)
        {
            if (ComputeTableRect(tables[i]).Contains(worldPos))
            {
                return tables[i].SymbolId;
            }
        }

        for (int i = annotations.Count - 1; i >= 0; i--)
        {
            if (IsBackgroundAnnotation(annotations[i].Kind) && ComputeAnnotationRect(annotations[i]).Contains(worldPos))
            {
                return annotations[i].AnnotationId;
            }
        }

        return null;
    }

    /// <summary>
    /// 命中测试任意外键连线、通用模型连线或批注虚线（供剪刀删除工具使用）。
    /// </summary>
    /// <param name="worldPos">点击世界坐标。</param>
    /// <returns>命中的连线或关系标识。</returns>
    private string? HitTestAnyEdgeOrNoteLink(Point worldPos)
    {
        foreach (CanvasNoteLinkItem link in NoteLinks ?? [])
        {
            if (TryGetNoteEndpoint(link.SourceId, out Rect sr)
                && TryGetNoteEndpoint(link.TargetId, out Rect tr)
                && DistancePointToSegment(worldPos, sr.Center, tr.Center) <= 8.0)
            {
                return link.LinkId;
            }
        }

        return HitTestAnyEdge(worldPos);
    }

    private string? HitConnectionEndpoint(Point point) => HitTestTopmostSymbolOrAnnotation(point) ??
        (ActiveTool == CanvasToolMode.ConnectNoteLink ? HitTestAnyEdge(point) : null);

    /// <summary>批注可绑定图元或具体连线图符，连线改道后跟随最长可见段的中点。</summary>
    /// <param name="id">批注链接指向的图符标识。</param>
    /// <param name="rect">图元外框或位于连线中点的零尺寸矩形。</param>
    /// <param name="entities">渲染时复用的遮挡矩形。单独命中连线时按当前布局收集。</param>
    /// <returns>图符及其连接端点均存在时为真。</returns>
    private bool TryGetNoteEndpoint(string id, out Rect rect, (double X, double Y, double W, double H)[]? entities = null)
    {
        if (TryGetSymbolRect(id, out rect)) return true;
        List<Point> path;
        if (Edges?.FirstOrDefault(e => e.SymbolId == id) is { } fk &&
            TryGetSymbolRect(fk.SourceSymbolId, out var source) && TryGetSymbolRect(fk.TargetSymbolId, out var target))
            path = GetEdgePath(fk, source, target, PreviewPoints(fk), DisplayPreferences, entities ?? EntityBounds(Nodes, ShapeNodes, Annotations));
        else if (GenericEdges?.FirstOrDefault(e => e.SymbolId == id) is { } edge &&
            TryGetSymbolRect(edge.SourceSymbolId, out var from) && TryGetSymbolRect(edge.TargetSymbolId, out var to))
            path = GetGenericEdgePath(edge, from, to, DisplayPreferences, entities ?? EntityBounds(Nodes, ShapeNodes, Annotations));
        else return false;
        if (path.Count < 2) return false;
        int end = Enumerable.Range(1, path.Count - 1).MaxBy(i =>
            double.Hypot(path[i].X - path[i - 1].X, path[i].Y - path[i - 1].Y));
        Point middle = new((path[end - 1].X + path[end].X) / 2, (path[end - 1].Y + path[end].Y) / 2);
        rect = new Rect(middle, new Size(0, 0));
        return true;
    }

    /// <summary>
    /// 查询任意符号或批注的当前世界坐标矩形。
    /// </summary>
    /// <param name="symbolId">符号或批注标识。</param>
    /// <param name="rect">输出矩形。</param>
    /// <returns>找到返回 <c>true</c>。</returns>
    private bool TryGetSymbolRect(string symbolId, out Rect rect)
    {
        foreach (CanvasTableNode t in Nodes ?? [])
        {
            if (string.Equals(t.SymbolId, symbolId, StringComparison.Ordinal))
            {
                rect = ComputeTableRect(t);
                return true;
            }
        }

        foreach (CanvasShapeNode s in ShapeNodes ?? [])
        {
            if (string.Equals(s.SymbolId, symbolId, StringComparison.Ordinal))
            {
                rect = ComputeShapeRect(s);
                return true;
            }
        }

        foreach (CanvasAnnotationItem a in Annotations ?? [])
        {
            if (string.Equals(a.AnnotationId, symbolId, StringComparison.Ordinal))
            {
                rect = ComputeAnnotationRect(a);
                return true;
            }
        }

        rect = default;
        return false;
    }

    /// <summary>
    /// 实时更新本地渲染图元的坐标以提供无卡顿 60FPS 拖拽预览。
    /// </summary>
    /// <param name="symbolId">符号或批注标识。</param>
    /// <param name="x">新 X。</param>
    /// <param name="y">新 Y。</param>
    private void ApplyLocalSymbolPosition(string symbolId, double x, double y)
    {
        foreach (CanvasTableNode t in Nodes ?? [])
        {
            if (string.Equals(t.SymbolId, symbolId, StringComparison.Ordinal))
            {
                t.X = x;
                t.Y = y;
                return;
            }
        }

        foreach (CanvasShapeNode s in ShapeNodes ?? [])
        {
            if (string.Equals(s.SymbolId, symbolId, StringComparison.Ordinal))
            {
                s.X = x;
                s.Y = y;
                return;
            }
        }

        foreach (CanvasAnnotationItem a in Annotations ?? [])
        {
            if (string.Equals(a.AnnotationId, symbolId, StringComparison.Ordinal))
            {
                a.X = x;
                a.Y = y;
                return;
            }
        }
    }

    /// <summary>
    /// 实时更新本地渲染图元的坐标与宽高以提供流畅八点控点缩放预览。
    /// </summary>
    /// <param name="symbolId">符号标识。</param>
    /// <param name="rect">新矩形边界。</param>
    private void ApplyLocalSymbolRect(string symbolId, Rect rect)
    {
        foreach (CanvasTableNode t in Nodes ?? [])
        {
            if (string.Equals(t.SymbolId, symbolId, StringComparison.Ordinal))
            {
                t.X = rect.X;
                t.Y = rect.Y;
                t.Width = rect.Width;
                t.Height = rect.Height;
                return;
            }
        }

        foreach (CanvasShapeNode s in ShapeNodes ?? [])
        {
            if (string.Equals(s.SymbolId, symbolId, StringComparison.Ordinal))
            {
                s.X = rect.X;
                s.Y = rect.Y;
                s.Width = rect.Width;
                s.Height = rect.Height;
                return;
            }
        }

        foreach (CanvasAnnotationItem a in Annotations ?? [])
        {
            if (string.Equals(a.AnnotationId, symbolId, StringComparison.Ordinal))
            {
                a.X = rect.X;
                a.Y = rect.Y;
                a.Width = rect.Width;
                a.Height = rect.Height;
                return;
            }
        }
    }

    /// <summary>
    /// 对单图元拖拽执行邻居边线/中心线 6px 智能吸附，并记录参考线坐标供画布绘制。
    /// </summary>
    /// <param name="movingId">正在拖动的图元标识。</param>
    /// <param name="x">候选 X（可能被吸附修正）。</param>
    /// <param name="y">候选 Y（可能被吸附修正）。</param>
    private void ApplySnapGuides(string movingId, ref double x, ref double y)
    {
        const double threshold = 6.0;
        if (!TryGetSymbolRect(movingId, out Rect movingRect))
        {
            return;
        }

        double w = movingRect.Width;
        double h = movingRect.Height;
        List<Rect> others = [];
        foreach (CanvasTableNode t in Nodes ?? [])
        {
            if (!string.Equals(t.SymbolId, movingId, StringComparison.Ordinal)) others.Add(ComputeTableRect(t));
        }

        foreach (CanvasShapeNode s in ShapeNodes ?? [])
        {
            if (!string.Equals(s.SymbolId, movingId, StringComparison.Ordinal)) others.Add(ComputeShapeRect(s));
        }

        foreach (Rect other in others)
        {
            if (Math.Abs(x - other.X) <= threshold) { x = other.X; _snapGuideX = other.X; }
            else if (Math.Abs((x + w / 2.0) - other.Center.X) <= threshold) { x = other.Center.X - w / 2.0; _snapGuideX = other.Center.X; }
            else if (Math.Abs((x + w) - other.Right) <= threshold) { x = other.Right - w; _snapGuideX = other.Right; }

            if (Math.Abs(y - other.Y) <= threshold) { y = other.Y; _snapGuideY = other.Y; }
            else if (Math.Abs((y + h / 2.0) - other.Center.Y) <= threshold) { y = other.Center.Y - h / 2.0; _snapGuideY = other.Center.Y; }
            else if (Math.Abs((y + h) - other.Bottom) <= threshold) { y = other.Bottom - h; _snapGuideY = other.Bottom; }
        }
    }

    /// <summary>
    /// 选中与框选矩形相交的全部图元与自由批注。
    /// </summary>
    /// <param name="worldBox">框选矩形。</param>
    private void SelectAllInWorldBox(Rect worldBox)
    {
        _multiSelectedIds.Clear();
        foreach (CanvasTableNode t in Nodes ?? [])
        {
            if (worldBox.Intersects(ComputeTableRect(t))) _multiSelectedIds.Add(t.SymbolId);
        }

        foreach (CanvasShapeNode s in ShapeNodes ?? [])
        {
            if (worldBox.Intersects(ComputeShapeRect(s))) _multiSelectedIds.Add(s.SymbolId);
        }

        foreach (CanvasAnnotationItem a in Annotations ?? [])
        {
            if (worldBox.Intersects(ComputeAnnotationRect(a))) _multiSelectedIds.Add(a.AnnotationId);
        }

        NotifyMultiSelectChanged();
        if (_multiSelectedIds.Count == 1)
        {
            string onlyId = _multiSelectedIds.First();
            if (SelectSymbolCommand?.CanExecute(onlyId) == true)
            {
                SelectSymbolCommand.Execute(onlyId);
            }
        }
    }

    /// <summary>外键使用关系标识，继承分支等通用连线使用图符标识，避免删掉同一关系的其他分支。</summary>
    private string? SelectedLineId() =>
        Edges?.FirstOrDefault(edge => edge.IsSelected)?.SymbolId
        ?? (GenericEdges?.FirstOrDefault(edge => edge.IsSelected) is { } selected ? EdgeTarget(selected) : null)
        ?? NoteLinks?.FirstOrDefault(link => link.IsSelected)?.LinkId;

    /// <summary>缺少独立图符标识的旧投影回退到关系标识。</summary>
    private static string EdgeTarget(CanvasGenericEdge edge) =>
        string.IsNullOrWhiteSpace(edge.SymbolId) ? edge.ModelRelationId : edge.SymbolId;

    /// <summary>
    /// 获取当前处于单选状态的唯一图元或批注标识（用于在画布绘制 8 点缩放控点）。
    /// </summary>
    /// <returns>唯一选中符号标识，否则返回 <c>null</c>。</returns>
    private string? GetSingleSelectedSymbolId()
    {
        if (_multiSelectedIds.Count == 1)
        {
            return _multiSelectedIds.First();
        }

        if (_multiSelectedIds.Count > 1)
        {
            return null;
        }

        foreach (CanvasTableNode t in Nodes ?? []) if (t.IsSelected) return t.SymbolId;
        foreach (CanvasShapeNode s in ShapeNodes ?? []) if (s.IsSelected) return s.SymbolId;
        foreach (CanvasAnnotationItem a in Annotations ?? []) if (a.IsSelected) return a.AnnotationId;
        return null;
    }

    /// <summary>
    /// 计算给定矩形周边 8 个缩放控点的中心坐标（顺序：NW, N, NE, E, SE, S, SW, W）。
    /// </summary>
    /// <param name="r">目标图元矩形。</param>
    /// <returns>8 个控点坐标数组。</returns>
    private static Point[] GetEightHandlePoints(Rect r)
    {
        return
        [
            new Point(r.Left, r.Top),
            new Point(r.Center.X, r.Top),
            new Point(r.Right, r.Top),
            new Point(r.Right, r.Center.Y),
            new Point(r.Right, r.Bottom),
            new Point(r.Center.X, r.Bottom),
            new Point(r.Left, r.Bottom),
            new Point(r.Left, r.Center.Y)
        ];
    }

    /// <summary>
    /// 检测世界坐标是否命中当前单选图元的 8 点缩放控点之一。
    /// </summary>
    /// <param name="worldPos">鼠标世界坐标。</param>
    /// <param name="symbolId">命中的图元标识。</param>
    /// <param name="handleIndex">控点索引（0~7）。</param>
    /// <param name="originalRect">缩放前原始矩形。</param>
    /// <returns>命中控点返回 <c>true</c>。</returns>
    private bool TryHitResizeHandle(Point worldPos, out string? symbolId, out int handleIndex, out Rect originalRect)
    {
        symbolId = GetSingleSelectedSymbolId();
        handleIndex = -1;
        originalRect = default;
        if (string.IsNullOrWhiteSpace(symbolId) || !TryGetSymbolRect(symbolId, out originalRect))
        {
            return false;
        }

        Point[] handles = GetEightHandlePoints(originalRect);
        for (int i = 0; i < handles.Length; i++)
        {
            if (Math.Abs(worldPos.X - handles[i].X) <= 7.0 && Math.Abs(worldPos.Y - handles[i].Y) <= 7.0)
            {
                handleIndex = i;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 根据拖拽的控点索引与位移向量计算新的图元边界矩形（保证最小尺寸 48x32）。
    /// </summary>
    /// <param name="orig">原始矩形。</param>
    /// <param name="handleIdx">控点索引（0~7）。</param>
    /// <param name="delta">鼠标世界位移。</param>
    /// <returns>更新后的矩形。</returns>
    private static Rect ComputeResizedRect(Rect orig, int handleIdx, Vector delta)
    {
        double left = orig.Left;
        double top = orig.Top;
        double right = orig.Right;
        double bottom = orig.Bottom;

        if (handleIdx is 0 or 6 or 7) left = Math.Min(right - 48, orig.Left + delta.X);
        if (handleIdx is 2 or 3 or 4) right = Math.Max(left + 48, orig.Right + delta.X);
        if (handleIdx is 0 or 1 or 2) top = Math.Min(bottom - 32, orig.Top + delta.Y);
        if (handleIdx is 4 or 5 or 6) bottom = Math.Max(top + 32, orig.Bottom + delta.Y);

        return new Rect(Math.Round(left / 4.0) * 4.0, Math.Round(top / 4.0) * 4.0, Math.Round((right - left) / 4.0) * 4.0, Math.Round((bottom - top) / 4.0) * 4.0);
    }

    /// <summary>
    /// 将任意对角两点规范化为宽高非负的标准矩形。
    /// </summary>
    /// <param name="a">起点。</param>
    /// <param name="b">终点。</param>
    /// <returns>规范化矩形。</returns>
    private static Rect NormalizeBox(Point a, Point b)
    {
        return new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
    }

    /// <summary>
    /// 绘制自由符号与批注图元（折角黄色 Note、网格 TitleBlock、文件夹 PackageBox、虚线 Area、FileObject、矢量图形等）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="ann">批注渲染项。</param>
    /// <param name="isMultiSelected">是否处于多选高亮状态。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawAnnotation(DrawingContext context, CanvasAnnotationItem ann, bool isMultiSelected, bool dark)
    {
        Rect rect = ComputeAnnotationRect(ann);
        bool selected = ann.IsSelected || isMultiSelected;
        Color fillColor = TryParseColor(ann.FillColor, Color.Parse("#FFFBE6"));
        Color strokeColor = selected ? Color.Parse("#1677FF") : TryParseColor(ann.StrokeColor, Color.Parse("#FAAD14"));
        IBrush fillBrush = fillColor.A == 0 ? Brushes.Transparent : new SolidColorBrush(dark && fillColor.A > 180 ? Color.FromArgb(44, strokeColor.R, strokeColor.G, strokeColor.B) : fillColor);
        IPen strokePen = new Pen(new SolidColorBrush(strokeColor), selected ? 2.2 : 1.4);
        IBrush textBrush = new SolidColorBrush(dark ? Color.Parse("#F1F5F9") : Color.Parse("#1F2937"));
        IBrush mutedBrush = new SolidColorBrush(dark ? Color.Parse("#CBD5E1") : Color.Parse("#475569"));

        switch (ann.Kind)
        {
            case DiagramAnnotationKind.Note:
                double fold = 18;
                StreamGeometry noteGeo = new();
                using (StreamGeometryContext g = noteGeo.Open())
                {
                    g.BeginFigure(new Point(rect.Left, rect.Top), true);
                    g.LineTo(new Point(rect.Right - fold, rect.Top));
                    g.LineTo(new Point(rect.Right, rect.Top + fold));
                    g.LineTo(new Point(rect.Right, rect.Bottom));
                    g.LineTo(new Point(rect.Left, rect.Bottom));
                    g.EndFigure(true);
                }

                context.DrawGeometry(fillBrush, strokePen, noteGeo);
                context.DrawLine(strokePen, new Point(rect.Right - fold, rect.Top), new Point(rect.Right - fold, rect.Top + fold));
                context.DrawLine(strokePen, new Point(rect.Right - fold, rect.Top + fold), new Point(rect.Right, rect.Top + fold));
                DrawAnnotationTitleAndBody(context, rect, ann.Title, ann.Text, textBrush, mutedBrush, 8, 8);
                break;

            case DiagramAnnotationKind.TitleBlock:
                context.DrawRectangle(fillBrush, strokePen, rect, 4, 4);
                context.DrawLine(strokePen, new Point(rect.Left, rect.Top + 30), new Point(rect.Right, rect.Top + 30));
                FormattedText titleTxt = CreateText(string.IsNullOrWhiteSpace(ann.Title) ? "模型图纸标题块" : ann.Title, 12.5, FontWeight.Bold, textBrush, rect.Width - 16);
                context.DrawText(titleTxt, new Point(rect.Left + 8, rect.Top + 7));
                DrawMultilineBody(context, ann.Text, new Rect(rect.Left + 8, rect.Top + 36, rect.Width - 16, rect.Height - 40), mutedBrush);
                break;

            case DiagramAnnotationKind.PackageBox:
                double tabW = Math.Min(110, rect.Width * 0.45);
                Rect tabRect = new(rect.Left, rect.Top, tabW, 22);
                Rect bodyRect = new(rect.Left, rect.Top + 20, rect.Width, Math.Max(24, rect.Height - 20));
                context.DrawRectangle(fillBrush, strokePen, tabRect, 3, 3);
                context.DrawRectangle(fillBrush, strokePen, bodyRect, 4, 4);
                FormattedText pkgTitle = CreateText(ann.Title, 11.5, FontWeight.SemiBold, textBrush, tabW - 10);
                context.DrawText(pkgTitle, new Point(tabRect.Left + 6, tabRect.Top + 3));
                DrawMultilineBody(context, ann.Text, new Rect(bodyRect.Left + 8, bodyRect.Top + 8, bodyRect.Width - 16, bodyRect.Height - 14), mutedBrush);
                break;

            case DiagramAnnotationKind.ArchitectureArea:
                IPen areaPen = new Pen(new SolidColorBrush(strokeColor), selected ? 2.2 : 1.5, DashStyle.Dash);
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(dark ? (byte)24 : (byte)36, strokeColor.R, strokeColor.G, strokeColor.B)), areaPen, rect, 10, 10);
                Rect badge = new(rect.Left + 10, rect.Top + 8, Math.Min(rect.Width - 20, 210), 22);
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(dark ? (byte)70 : (byte)48, strokeColor.R, strokeColor.G, strokeColor.B)), null, badge, 4, 4);
                FormattedText areaLabel = CreateText(ann.Title, 11.5, FontWeight.SemiBold, textBrush, badge.Width - 10);
                context.DrawText(areaLabel, new Point(badge.Left + 6, badge.Top + 3));
                break;

            case DiagramAnnotationKind.FileObject:
                context.DrawRectangle(fillBrush, strokePen, rect, 6, 6);
                FormattedText fileTitle = CreateText($"[FILE] {ann.Title}", 12, FontWeight.SemiBold, textBrush, rect.Width - 16);
                context.DrawText(fileTitle, new Point(rect.Left + 8, rect.Top + 10));
                DrawMultilineBody(context, ann.Text, new Rect(rect.Left + 8, rect.Top + 34, rect.Width - 16, rect.Height - 40), mutedBrush);
                break;

            case DiagramAnnotationKind.ExtendedObject:
                context.DrawRectangle(fillBrush, strokePen, rect, 8, 8);
                FormattedText extTitle = CreateText($"«Extended» {ann.Title}", 12, FontWeight.SemiBold, textBrush, rect.Width - 16);
                context.DrawText(extTitle, new Point(rect.Left + 8, rect.Top + 10));
                DrawMultilineBody(context, ann.Text, new Rect(rect.Left + 8, rect.Top + 34, rect.Width - 16, rect.Height - 40), mutedBrush);
                break;

            case DiagramAnnotationKind.FreeText:
                if (selected)
                {
                    context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#1677FF")), 1.2, DashStyle.Dash), rect, 3, 3);
                }

                DrawAnnotationTitleAndBody(context, rect, ann.Title, ann.Text, textBrush, mutedBrush, 4, 4);
                break;

            case DiagramAnnotationKind.Rectangle:
                context.DrawRectangle(fillBrush, strokePen, rect);
                DrawCenteredAnnotationLabel(context, rect, ann.Title, textBrush);
                break;

            case DiagramAnnotationKind.RoundedRectangle:
                context.DrawRectangle(fillBrush, strokePen, rect, 14, 14);
                DrawCenteredAnnotationLabel(context, rect, ann.Title, textBrush);
                break;

            case DiagramAnnotationKind.Ellipse:
                context.DrawEllipse(fillBrush, strokePen, rect.Center, rect.Width / 2.0, rect.Height / 2.0);
                DrawCenteredAnnotationLabel(context, rect, ann.Title, textBrush);
                break;

            case DiagramAnnotationKind.Line:
                context.DrawLine(new Pen(new SolidColorBrush(strokeColor), selected ? 2.6 : 2.0), new Point(rect.Left, rect.Bottom), new Point(rect.Right, rect.Top));
                break;

            case DiagramAnnotationKind.Arc:
                StreamGeometry arcGeo = new();
                using (StreamGeometryContext g = arcGeo.Open())
                {
                    g.BeginFigure(new Point(rect.Left, rect.Bottom), false);
                    g.QuadraticBezierTo(new Point(rect.Left + rect.Width * 0.25, rect.Top), new Point(rect.Right, rect.Top + rect.Height * 0.2));
                    g.EndFigure(false);
                }

                context.DrawGeometry(null, new Pen(new SolidColorBrush(strokeColor), selected ? 2.6 : 2.0), arcGeo);
                break;

            case DiagramAnnotationKind.Polyline:
                StreamGeometry polyGeo = new();
                using (StreamGeometryContext g = polyGeo.Open())
                {
                    g.BeginFigure(new Point(rect.Left, rect.Bottom), false);
                    g.LineTo(new Point(rect.Left + rect.Width * 0.32, rect.Top + rect.Height * 0.2));
                    g.LineTo(new Point(rect.Left + rect.Width * 0.65, rect.Top + rect.Height * 0.72));
                    g.LineTo(new Point(rect.Right, rect.Top));
                    g.EndFigure(false);
                }

                context.DrawGeometry(null, new Pen(new SolidColorBrush(strokeColor), selected ? 2.6 : 2.0), polyGeo);
                break;
        }
    }

    /// <summary>
    /// 绘制批注标题与多行正文内容。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="rect">容器矩形。</param>
    /// <param name="title">标题。</param>
    /// <param name="text">正文。</param>
    /// <param name="titleBrush">标题画刷。</param>
    /// <param name="bodyBrush">正文画刷。</param>
    /// <param name="padX">水平内边距。</param>
    /// <param name="padY">垂直内边距。</param>
    private static void DrawAnnotationTitleAndBody(
        DrawingContext context,
        Rect rect,
        string title,
        string text,
        IBrush titleBrush,
        IBrush bodyBrush,
        double padX,
        double padY)
    {
        double y = rect.Top + padY;
        if (!string.IsNullOrWhiteSpace(title))
        {
            FormattedText titleFmt = CreateText(title, 12, FontWeight.SemiBold, titleBrush, rect.Width - padX * 2 - 14);
            context.DrawText(titleFmt, new Point(rect.Left + padX, y));
            y += 20;
        }

        DrawMultilineBody(context, text, new Rect(rect.Left + padX, y, rect.Width - padX * 2, Math.Max(16, rect.Bottom - y - 4)), bodyBrush);
    }

    /// <summary>
    /// 绘制多行自动换行批注正文。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="text">正文。</param>
    /// <param name="bounds">可用文本区域。</param>
    /// <param name="brush">画刷。</param>
    private static void DrawMultilineBody(DrawingContext context, string text, Rect bounds, IBrush brush)
    {
        if (string.IsNullOrWhiteSpace(text) || bounds.Width < 16 || bounds.Height < 12)
        {
            return;
        }

        FormattedText body = new(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Normal),
            11,
            brush)
        {
            MaxTextWidth = bounds.Width,
            MaxTextHeight = bounds.Height,
            Trimming = TextTrimming.CharacterEllipsis
        };
        context.DrawText(body, new Point(bounds.Left, bounds.Top));
    }

    /// <summary>
    /// 在矢量形状正中绘制简短标题。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="rect">图形区域。</param>
    /// <param name="title">文本。</param>
    /// <param name="brush">画刷。</param>
    private static void DrawCenteredAnnotationLabel(DrawingContext context, Rect rect, string title, IBrush brush)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return;
        }

        FormattedText fmt = CreateText(title, 11.5, FontWeight.SemiBold, brush, rect.Width - 12);
        context.DrawText(fmt, new Point(rect.Center.X - fmt.Width / 2.0, rect.Center.Y - fmt.Height / 2.0));
    }

    /// <summary>
    /// 绘制批注虚线连接线（NoteLink）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="link">批注连线对象。</param>
    /// <param name="sr">源图元矩形。</param>
    /// <param name="tr">目标图元矩形。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawNoteLink(DrawingContext context, CanvasNoteLinkItem link, Rect sr, Rect tr, bool dark)
    {
        Color color = link.IsSelected ? Color.Parse("#1677FF") : dark ? Color.Parse("#FAAD14") : Color.Parse("#D48806");
        IPen pen = new Pen(new SolidColorBrush(color), link.IsSelected ? 3 : 1.5, DashStyle.Dash);
        context.DrawLine(pen, sr.Center, tr.Center);

        if (!string.IsNullOrWhiteSpace(link.Label))
        {
            Point mid = new((sr.Center.X + tr.Center.X) / 2.0, (sr.Center.Y + tr.Center.Y) / 2.0);
            FormattedText txt = CreateText(link.Label, 10.5, FontWeight.Normal, new SolidColorBrush(color), 140);
            Rect pill = new(mid.X - txt.Width / 2.0 - 4, mid.Y - txt.Height / 2.0 - 2, txt.Width + 8, txt.Height + 4);
            context.DrawRectangle(new SolidColorBrush(dark ? Color.Parse("#1F2430") : Color.Parse("#FFFBE6")), null, pill, 3, 3);
            context.DrawText(txt, new Point(pill.X + 4, pill.Y + 2));
        }
    }

    /// <summary>
    /// 绘制 UML 用例图参与者火柴人（Actor）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawUmlActor(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        Rect r = ComputeShapeRect(node);
        Color accent = node.IsSelected ? Color.Parse("#1677FF") : TryParseColor(node.AccentColor, Color.Parse("#2F54EB"));
        IPen pen = new Pen(new SolidColorBrush(accent), 2.0);
        double cx = r.Center.X;
        double headY = r.Top + 16;

        context.DrawEllipse(new SolidColorBrush(dark ? Color.Parse("#1E2430") : Color.Parse("#FFFFFF")), pen, new Point(cx, headY), 11, 11);
        context.DrawLine(pen, new Point(cx, headY + 11), new Point(cx, headY + 46));
        context.DrawLine(pen, new Point(cx - 22, headY + 24), new Point(cx + 22, headY + 24));
        context.DrawLine(pen, new Point(cx, headY + 46), new Point(cx - 18, headY + 72));
        context.DrawLine(pen, new Point(cx, headY + 46), new Point(cx + 18, headY + 72));

        FormattedText label = CreateText(node.Title, 11.5, FontWeight.SemiBold, new SolidColorBrush(dark ? Color.Parse("#F1F5F9") : Color.Parse("#111827")), r.Width + 32);
        context.DrawText(label, new Point(cx - label.Width / 2.0, r.Bottom - 18));
    }

    /// <summary>
    /// 绘制 UML 椭圆业务用例（Use Case）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawUmlUseCase(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        Rect r = ComputeShapeRect(node);
        Color accent = node.IsSelected ? Color.Parse("#1677FF") : TryParseColor(node.AccentColor, Color.Parse("#1677FF"));
        IBrush fill = new SolidColorBrush(dark ? Color.Parse("#1B2840") : Color.Parse("#E6F4FF"));
        context.DrawEllipse(fill, new Pen(new SolidColorBrush(accent), node.IsSelected ? 2.4 : 1.6), r.Center, r.Width / 2.0, r.Height / 2.0);
        FormattedText label = CreateText(node.Title, 12, FontWeight.SemiBold, new SolidColorBrush(dark ? Color.Parse("#F1F5F9") : Color.Parse("#111827")), r.Width - 20);
        context.DrawText(label, new Point(r.Center.X - label.Width / 2.0, r.Center.Y - label.Height / 2.0));
    }

    /// <summary>
    /// 绘制 UML 时序图对象生命线（顶部矩形头 + 垂直虚线）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawUmlLifeline(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        Rect r = ComputeShapeRect(node);
        Color accent = node.IsSelected ? Color.Parse("#1677FF") : TryParseColor(node.AccentColor, Color.Parse("#722ED1"));
        bool native = node.SequenceLifelineEndOffset.HasValue;
        Rect head = new(r.Left, r.Top, r.Width, native ? r.Height : Math.Min(44, r.Height));
        double fontSize = native ? Math.Clamp(head.Height * .25, 12, 38) : 12;
        context.DrawRectangle(new SolidColorBrush(dark ? Color.Parse("#202E44") : Color.Parse("#EDF5FF")),
            new Pen(new SolidColorBrush(accent), native ? 2.6 : 1.8), head, 4, 4);
        FormattedText label = CreateText(node.Title, fontSize, FontWeight.SemiBold, new SolidColorBrush(dark ? Color.Parse("#F1F5F9") : Color.Parse("#111827")), head.Width - 12);
        context.DrawText(label, new Point(head.Center.X - label.Width / 2.0, head.Center.Y - label.Height / 2.0));
        double bottom = native ? r.Y + node.SequenceLifelineEndOffset!.Value : r.Bottom;
        context.DrawLine(new Pen(new SolidColorBrush(accent), native ? 2.5 : 1.6, new DashStyle([3, 3], 0)),
            new Point(head.Center.X, head.Bottom), new Point(head.Center.X, bottom));
    }

    /// <summary>
    /// 绘制 UML 状态图初始黑圆或终态牛眼圆节点。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="node">节点快照。</param>
    /// <param name="isFinal">是否为终态节点。</param>
    /// <param name="dark">是否暗色模式。</param>
    private static void DrawUmlInitialOrFinalState(DrawingContext context, CanvasShapeNode node, bool isFinal, bool dark)
    {
        Rect r = ComputeShapeRect(node);
        double rad = Math.Min(r.Width, r.Height) / 2.0 - 2;
        Color color = isFinal ? Color.Parse("#FF4D4F") : (dark ? Color.Parse("#F1F5F9") : Color.Parse("#1F2937"));
        if (isFinal)
        {
            context.DrawEllipse(null, new Pen(new SolidColorBrush(color), 2.2), r.Center, rad, rad);
            context.DrawEllipse(new SolidColorBrush(color), null, r.Center, rad * 0.58, rad * 0.58);
        }
        else
        {
            context.DrawEllipse(new SolidColorBrush(color), null, r.Center, rad, rad);
        }
    }

    /// <summary>
    /// 绘制多选图元蓝色虚线外框高亮。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="rect">目标矩形。</param>
    private static void DrawMultiSelectOutline(DrawingContext context, Rect rect)
    {
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#1677FF")), 2.0, DashStyle.Dash), rect.Inflate(3), 6, 6);
    }

    /// <summary>
    /// 绘制单选图元的 8 个白色蓝框缩放控点。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="symbolRects">全部图元矩形字典。</param>
    private void DrawResizeHandlesOverlay(DrawingContext context, Dictionary<string, Rect> symbolRects)
    {
        if (ActiveTool != CanvasToolMode.Pointer)
        {
            return;
        }

        string? selectedId = GetSingleSelectedSymbolId();
        if (string.IsNullOrWhiteSpace(selectedId) || !symbolRects.TryGetValue(selectedId, out Rect r))
        {
            return;
        }

        IBrush handleFill = new SolidColorBrush(Colors.White);
        IPen handleBorder = new Pen(new SolidColorBrush(Color.Parse("#1677FF")), 1.5);
        foreach (Point pt in GetEightHandlePoints(r))
        {
            context.DrawRectangle(handleFill, handleBorder, new Rect(pt.X - 4, pt.Y - 4, 8, 8));
        }
    }

    /// <summary>
    /// 绘制拖拽对齐吸附参考线（水平与垂直蓝色虚线）。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    private void DrawAlignmentGuides(DrawingContext context)
    {
        IPen guidePen = new Pen(new SolidColorBrush(Color.FromArgb(190, 22, 119, 255)), 1.2, DashStyle.Dash);
        if (_snapGuideX.HasValue)
        {
            context.DrawLine(guidePen, new Point(_snapGuideX.Value, -4000), new Point(_snapGuideX.Value, 6000));
        }

        if (_snapGuideY.HasValue)
        {
            context.DrawLine(guidePen, new Point(-4000, _snapGuideY.Value), new Point(6000, _snapGuideY.Value));
        }
    }

    /// <summary>
    /// 绘制拉框多选或框选缩放矩形。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    private void DrawMarqueeOrZoomBoxOverlay(DrawingContext context)
    {
        if (!_isMarqueeSelecting && !_isZoomBoxing)
        {
            return;
        }

        Rect box = NormalizeBox(_boxStartWorld, _boxCurrentWorld);
        Color accent = _isZoomBoxing ? Color.Parse("#722ED1") : Color.Parse("#1677FF");
        context.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(36, accent.R, accent.G, accent.B)),
            new Pen(new SolidColorBrush(accent), 1.4, DashStyle.Dash),
            box);
    }

    /// <summary>
    /// 绘制拖拽连线时的实时蓝色橡皮筋预览线及目标图元绿色高亮框。
    /// </summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="symbolRects">全部图元矩形字典。</param>
    private void DrawRubberBandConnectOverlay(DrawingContext context, Dictionary<string, Rect> symbolRects)
    {
        if (_connectSourceId is null)
        {
            return;
        }

        Point endPt = _connectCurrentWorld;
        if (!string.IsNullOrWhiteSpace(_connectHoverTargetId) && symbolRects.TryGetValue(_connectHoverTargetId, out Rect targetRect))
        {
            endPt = targetRect.Center;
            context.DrawRectangle(
                new SolidColorBrush(Color.FromArgb(35, 82, 196, 26)),
                new Pen(new SolidColorBrush(Color.Parse("#52C41A")), 2.6),
                targetRect.Inflate(5),
                8,
                8);
        }

        IPen rubberPen = new Pen(new SolidColorBrush(Color.Parse("#1677FF")), 2.2, DashStyle.Dash);
        context.DrawLine(rubberPen, _connectSourceAnchorWorld, endPt);
        context.DrawEllipse(new SolidColorBrush(Color.Parse("#1677FF")), null, endPt, 4.5, 4.5);
    }

    /// <summary>执行工具栏发出的视图导航动作令牌（FitAll / ActualSize / Back / Forward）。</summary>
    /// <param name="token">动作令牌字符串。</param>
    private void ExecuteViewportActionToken(string token)
    {
        string action = token.Split(':')[0];
        switch (action)
        {
            case "FitAll": FitAllToViewport(); break;
            case "ActualSize": ResetActualSizeViewport(); break;
            case "Back": NavigateViewBack(); break;
            case "Forward": NavigateViewForward(); break;
        }
    }

    /// <summary>计算全图外包范围并自动缩放居中适配视口（F8 全图）。</summary>
    private void FitAllToViewport() => CurrentNavigation.Fit(ComputeAllContentBounds(), Bounds.Size);

    /// <summary>重置画布为 100% 实际尺寸并回到左上原点（F5 实际尺寸）。</summary>
    private void ResetActualSizeViewport() => CurrentNavigation.MoveTo(DiagramViewport.Initial);

    /// <summary>将一次抓手或缩略图拖动的最终结果记录到当前图纸。</summary>
    private void RecordViewSnapshot() => CurrentNavigation.MoveTo(new DiagramViewport(ZoomLevel, new Vector(_panX, _panY)));

    /// <summary>在当前图纸的视图历史中后退一步（F9）。</summary>
    private void NavigateViewBack() => CurrentNavigation.GoBack();

    /// <summary>在当前图纸的视图历史中前进一步（Shift+F9）。</summary>
    private void NavigateViewForward() => CurrentNavigation.GoForward();

    /// <summary>计算绘制图元、泳道、批注和手工连线折点的完整世界坐标范围。</summary>
    private Rect? ComputeAllContentBounds()
    {
        Rect? union = null;
        void Include(Rect rect) => union = union?.Union(rect) ?? rect;
        foreach (CanvasTableNode table in Nodes ?? []) Include(ComputeTableRect(table));
        foreach (CanvasShapeNode shape in ShapeNodes ?? []) Include(MeasureSequenceLifeline(shape, ComputeShapeRect(shape)));
        foreach (var frame in SequenceFrames ?? []) Include(new Rect(frame.X, frame.Y, frame.Width, frame.Height));
        foreach (CanvasAnnotationItem annotation in Annotations ?? []) Include(ComputeAnnotationRect(annotation));
        foreach (CanvasLaneBand lane in Lanes ?? []) Include(new Rect(lane.X, lane.Y, lane.Width, lane.Height));
        foreach (CanvasForeignKeyEdge edge in Edges ?? [])
        {
            if (DisplayPreferences?.LineRoutingStyle == "Direct") break;
            foreach (DiagramPoint bend in edge.BendPoints) Include(new Rect(bend.X, bend.Y, 1, 1));
        }
        foreach (var edge in GenericEdges ?? [])
        {
            if ((edge.UsesErRouting || edge.ErEndpoints.HasValue) && DisplayPreferences?.LineRoutingStyle == "Direct") continue;
            foreach (var bend in edge.BendPoints) Include(new Rect(bend.X, bend.Y, 1, 1));
        }
        return union;
    }

    /// <summary>在世界坐标系绘制打印分页虚线网格（默认按 A4 可打印区域步进）。</summary>
    private static void DrawPageBreakGrid(DrawingContext context, bool dark)
    {
        const double pageW = 794;
        const double pageH = 1123;
        IPen pen = new Pen(new SolidColorBrush(dark ? Color.FromArgb(95, 96, 165, 250) : Color.FromArgb(120, 22, 119, 255)), 1.2, DashStyle.Dash);
        for (int c = 0; c <= 6; c++)
        {
            context.DrawLine(pen, new Point(c * pageW, 0), new Point(c * pageW, pageH * 4));
        }

        for (int r = 0; r <= 4; r++)
        {
            context.DrawLine(pen, new Point(0, r * pageH), new Point(pageW * 6, r * pageH));
        }
    }

    /// <summary>在选中外键连线上绘制已有转折点圆形控点与中点绿色新增控点（拖拽即可调折线）。</summary>
    /// <param name="context">绘制交互手柄的画布上下文。</param>
    /// <param name="symbolRects">当前图符标识到可见矩形的映射。</param>
    /// <param name="entities">与当前帧的连线绘制共用的遮挡范围。</param>
    private void DrawSelectedEdgeBendHandles(DrawingContext context, Dictionary<string, Rect> symbolRects,
        (double X, double Y, double W, double H)[] entities)
    {
        if (ActiveTool != CanvasToolMode.Pointer) return;
        foreach (var (_, path) in SelectedConceptualPaths(entities)) DrawEndpointHandles(context, path);
        foreach (CanvasForeignKeyEdge fk in Edges ?? [])
        {
            if (!fk.IsSelected) continue;
            if (!symbolRects.TryGetValue(fk.SourceSymbolId, out Rect sr) || !symbolRects.TryGetValue(fk.TargetSymbolId, out Rect tr)) continue;

            var bends = PreviewPoints(fk);
            List<Point> pts = GetEdgePath(fk, sr, tr, bends, DisplayPreferences, entities);
            if (pts.Count < 2) continue;
            DrawEndpointHandles(context, pts);
            if (DisplayPreferences?.LineRoutingStyle == "Direct") continue;

            IBrush bendFill = new SolidColorBrush(Color.Parse("#1677FF"));
            IPen whiteRing = new Pen(Brushes.White, 1.8);
            foreach (DiagramPoint bp in bends)
            {
                var point = new Point(bp.X, bp.Y);
                if (pts.Contains(point)) context.DrawEllipse(bendFill, whiteRing, point, 5.5, 5.5);
            }

            IBrush addFill = new SolidColorBrush(Color.Parse("#52C41A"));
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Point mid = new((pts[i].X + pts[i + 1].X) / 2.0, (pts[i].Y + pts[i + 1].Y) / 2.0);
                context.DrawEllipse(addFill, whiteRing, mid, 4.5, 4.5);
            }
        }
    }

    /// <summary>命中测试当前选中外键连线的转折点或中点新增控点。</summary>
    /// <param name="worldPos">鼠标在图纸逻辑坐标系中的位置。</param>
    /// <param name="hitEdge">命中的外键图符，未命中时为空。</param>
    /// <param name="bendIndex">原始折点或独立草稿中用于拖动、插入的下标。</param>
    /// <param name="isAddMidpoint">命中绿色新增控点时为真。</param>
    /// <param name="visibleBends">自动路径或遮挡改道时按可见路径新建的编辑草稿，其他情况为空。</param>
    /// <returns>命中可见控点时为真。被避让的原始折点保留在模型中，但不接受点击。</returns>
    private bool TryHitSelectedEdgeBendHandle(Point worldPos, out CanvasForeignKeyEdge? hitEdge, out int bendIndex,
        out bool isAddMidpoint, out List<DiagramPoint>? visibleBends)
    {
        hitEdge = null;
        bendIndex = -1;
        isAddMidpoint = false;
        visibleBends = null;
        if (DisplayPreferences?.LineRoutingStyle == "Direct") return false;

        (double X, double Y, double W, double H)[]? entities = null;
        foreach (CanvasForeignKeyEdge fk in Edges ?? [])
        {
            if (!fk.IsSelected) continue;
            if (!TryGetSymbolRect(fk.SourceSymbolId, out Rect sr) || !TryGetSymbolRect(fk.TargetSymbolId, out Rect tr)) continue;

            entities ??= EntityBounds(Nodes, ShapeNodes, Annotations);
            List<int> insertIndices = [];
            var pts = GetErPath(sr, tr, fk.SourceSymbolId == fk.TargetSymbolId, fk.BendPoints,
                fk.SourceAnchor, fk.TargetAnchor, DisplayPreferences, fk.ParallelLane, insertIndices, entities);
            bool useVisiblePath = fk.BendPoints.Count == 0;
            for (int i = 0; i < fk.BendPoints.Count; i++)
            {
                if (!pts.Contains(new Point(fk.BendPoints[i].X, fk.BendPoints[i].Y)))
                {
                    useVisiblePath = true;
                    continue;
                }
                if (double.Hypot(worldPos.X - fk.BendPoints[i].X, worldPos.Y - fk.BendPoints[i].Y) <= 8.0)
                {
                    hitEdge = fk;
                    bendIndex = i;
                    return true;
                }
            }

            for (int i = 0; i < pts.Count - 1; i++)
            {
                Point mid = new((pts[i].X + pts[i + 1].X) / 2.0, (pts[i].Y + pts[i + 1].Y) / 2.0);
                if (double.Hypot(worldPos.X - mid.X, worldPos.Y - mid.Y) <= 7.5)
                {
                    hitEdge = fk;
                    // 自动路径或旧折点被遮住时，按可见折线建立独立草稿，取消拖动不会改写模型。
                    if (useVisiblePath)
                        visibleBends = pts.Skip(1).Take(pts.Count - 2).Select(p => new DiagramPoint(p.X, p.Y)).ToList();
                    bendIndex = useVisiblePath ? i : insertIndices[i];
                    isAddMidpoint = true;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>外键绘制、命中和加点共用可见路径，只有中间折点会固定走线。</summary>
    /// <param name="edge">包含原生锚点和平行线位置的外键快照。</param>
    /// <param name="source">当前起点表矩形。</param>
    /// <param name="target">当前终点表矩形。</param>
    /// <param name="bends">外键当前已提交或拖动中的中间点。</param>
    /// <param name="preferences">图纸走线设置，默认采用正交模式。</param>
    /// <param name="entities">当前可见的表、实体与批注矩形，单位为图纸逻辑像素。</param>
    /// <returns>从起点表到终点表的完整可见路径。</returns>
    private static List<Point> GetEdgePath(CanvasForeignKeyEdge edge, Rect source, Rect target, IReadOnlyList<DiagramPoint> bends,
        DiagramDisplayPreferences? preferences, (double X, double Y, double W, double H)[] entities)
    {
        bool self = edge.SourceSymbolId == edge.TargetSymbolId;
        var start = edge.SourceAnchor;
        var end = edge.TargetAnchor;
        if (edge.BendPoints.Count == 0 && bends.Count > 0)
        {
            // 首次拖动中点的草稿尚未提交，先用原自动线的可见端点，取消拖动不影响原生锚点。
            var route = GetErPath(source, target, self, [], start, end, preferences, edge.ParallelLane, entities: entities);
            start = new DiagramPoint(route[0].X, route[0].Y);
            end = new DiagramPoint(route[^1].X, route[^1].Y);
        }
        return GetErPath(source, target, self, bends, start, end, preferences, edge.ParallelLane, entities: entities);
    }

    /// <summary>概念和逻辑关系及继承连线按实时边界自动规整，其他模型保留各自的原生连接方式。</summary>
    /// <param name="edge">通用连线的画布快照。</param>
    /// <param name="source">起点图元矩形。</param>
    /// <param name="target">终点图元矩形。</param>
    /// <param name="preferences">图纸显示偏好。</param>
    /// <param name="entities">同帧实体的可见边界。</param>
    /// <returns>绘制和命中共用的顶点序列。</returns>
    private static List<Point> GetGenericEdgePath(CanvasGenericEdge edge, Rect source, Rect target, DiagramDisplayPreferences? preferences,
        (double X, double Y, double W, double H)[]? entities)
    {
        if (edge.UsesErRouting || edge.ErEndpoints.HasValue)
        {
            List<Point> path = GetErPath(source, target, edge.SourceSymbolId == edge.TargetSymbolId, edge.BendPoints,
                edge.SourceAnchor, edge.TargetAnchor, preferences, edge.ParallelLane, entities: entities);
            if (path.Count >= 2)
            {
                if (edge.SourceIsInheritanceHub) path[0] = SnapToInheritanceHub(source, path[0], path[1]);
                if (edge.TargetIsInheritanceHub) path[^1] = SnapToInheritanceHub(target, path[^1], path[^2]);
            }
            return path;
        }
        return edge.BendPoints.Count == 0 && edge.SourceAnchor is null && edge.TargetAnchor is null
            ? ComputeOrthogonalPath(source, target, edge.SourceSymbolId, edge.TargetSymbolId)
            : BuildRoutedPath(source, target, edge.BendPoints, edge.SourceAnchor, edge.TargetAnchor);
    }

    /// <summary>返回只用于当前渲染的路径；打印、模型及命令历史始终读取已提交坐标。</summary>
    private IReadOnlyList<DiagramPoint> PreviewPoints(CanvasForeignKeyEdge edge) =>
        ReferenceEquals(edge, _draggingBendEdge) && _draggingBendPoints != null ? _draggingBendPoints : edge.BendPoints;

    /// <summary>丢弃折点草稿并释放属于本次拖动的鼠标捕获，重绘原路径。</summary>
    private void ClearBendPreview()
    {
        _draggingBendEdge = null;
        _draggingBendPoints = null;
        _draggingBendIndex = -1;
        var pointer = _bendPointer;
        _bendPointer = null;
        if (pointer?.Captured == this) pointer.Capture(null);
        InvalidateVisual();
    }

    /// <summary>切换窗口导致捕获丢失时撤销未完成的折点编辑。</summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_columnDrag != null || _endpointDrag != null)
        {
            _columnDrag = null;
            _endpointDrag = null;
            InvalidateVisual();
        }
        if (_draggingBendEdge is not null) ClearBendPreview();
    }

    /// <summary>提交外键连线转折点更新命令。</summary>
    private void CommitBendPoints(CanvasForeignKeyEdge edge, IReadOnlyList<DiagramPoint> points)
    {
        CanvasBendPointRequest req = new(edge.SymbolId, points.Select(p => p.Clone()).ToList());
        if (UpdateEdgeBendPointsCommand?.CanExecute(req) == true)
        {
            UpdateEdgeBendPointsCommand.Execute(req);
        }
    }

    /// <summary>在画布右上角绘制 CAD 工程标题框（Model / DBMS / 图元计数）。</summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="text">标题框内容。</param>
    /// <param name="palette">当前生效的主题色板。</param>
    private void DrawCanvasTitleBlock(DrawingContext context, string text, WorkbenchThemePalette palette)
    {
        FormattedText ft = CreateText(text, 11.5, FontWeight.SemiBold, new SolidColorBrush(palette.TableHeaderFgColor), 420);
        double boxW = ft.Width + 22;
        double boxH = ft.Height + 10;
        Rect rect = new(Bounds.Width - boxW - 14, 12, boxW, boxH);
        double r = Math.Min(2.0, palette.CardCornerRadius);

        context.DrawRectangle(
            palette.HudBgBrush,
            new Pen(new SolidColorBrush(palette.TableBorderColor), 1.25),
            rect,
            r,
            r);
        context.DrawText(ft, new Point(rect.X + 11, rect.Y + 5));
    }

    /// <summary>在画布右下角绘制实时缩略图鹰眼导航窗（Overview Minimap），完整遵循主题色板配色。</summary>
    /// <param name="context">绘图上下文。</param>
    /// <param name="palette">当前生效的主题色板。</param>
    private void DrawOverviewMinimap(DrawingContext context, WorkbenchThemePalette palette)
    {
        const double mapW = 168;
        const double mapH = 112;
        const double margin = 12;
        Rect mapRect = new(Bounds.Width - mapW - margin, Bounds.Height - mapH - margin, mapW, mapH);
        _minimapScreenRect = mapRect;

        Rect content = ComputeAllContentBounds()?.Inflate(60) ?? new Rect(0, 0, 1200, 800);
        _minimapWorldBounds = content;

        double radius = Math.Min(3.0, palette.CardCornerRadius);
        context.DrawRectangle(
            palette.HudBgBrush,
            new Pen(new SolidColorBrush(palette.TableBorderColor), 1.1),
            mapRect,
            radius,
            radius);

        double scale = Math.Min((mapW - 12) / Math.Max(1, content.Width), (mapH - 12) / Math.Max(1, content.Height));
        double ox = mapRect.X + 6 - content.X * scale;
        double oy = mapRect.Y + 6 - content.Y * scale;

        IBrush nodeFill = new SolidColorBrush(palette.TableHeaderBgColor);
        IPen nodeBorder = new Pen(new SolidColorBrush(palette.TableBorderColor), 0.75);
        foreach (CanvasTableNode t in Nodes ?? [])
        {
            Rect r = ComputeTableRect(t);
            context.DrawRectangle(nodeFill, nodeBorder, new Rect(ox + r.X * scale, oy + r.Y * scale, Math.Max(4, r.Width * scale), Math.Max(3, r.Height * scale)), 1, 1);
        }

        IBrush shapeFill = new SolidColorBrush(palette.EdgeColor);
        foreach (CanvasShapeNode s in ShapeNodes ?? [])
        {
            Rect r = ComputeShapeRect(s);
            context.DrawRectangle(shapeFill, nodeBorder, new Rect(ox + r.X * scale, oy + r.Y * scale, Math.Max(4, r.Width * scale), Math.Max(3, r.Height * scale)), 1, 1);
        }

        // 当前可见视口主题强调框
        double zoom = DiagramViewport.NormalizeZoom(ZoomLevel);
        Rect visibleWorld = new(-_panX / zoom, -_panY / zoom, Bounds.Width / zoom, Bounds.Height / zoom);
        Rect vpRect = new(
            Math.Clamp(ox + visibleWorld.X * scale, mapRect.Left + 2, mapRect.Right - 8),
            Math.Clamp(oy + visibleWorld.Y * scale, mapRect.Top + 2, mapRect.Bottom - 8),
            Math.Clamp(visibleWorld.Width * scale, 10, mapRect.Width - 6),
            Math.Clamp(visibleWorld.Height * scale, 8, mapRect.Height - 6));
        context.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(38, palette.SelectionColor.R, palette.SelectionColor.G, palette.SelectionColor.B)),
            new Pen(new SolidColorBrush(palette.SelectionColor), 1.3),
            vpRect);
    }

    /// <summary>根据用户在缩略图鹰眼内点击/拖拽的屏幕坐标平滑平移主画布视口。</summary>
    private void PanViewportFromMinimapPoint(Point screenPos)
    {
        if (_minimapScreenRect.Width <= 0 || _minimapWorldBounds.Width <= 0) return;
        double scale = Math.Min((_minimapScreenRect.Width - 12) / Math.Max(1, _minimapWorldBounds.Width), (_minimapScreenRect.Height - 12) / Math.Max(1, _minimapWorldBounds.Height));
        double ox = _minimapScreenRect.X + 6 - _minimapWorldBounds.X * scale;
        double oy = _minimapScreenRect.Y + 6 - _minimapWorldBounds.Y * scale;

        double targetWorldX = (screenPos.X - ox) / Math.Max(0.0001, scale);
        double targetWorldY = (screenPos.Y - oy) / Math.Max(0.0001, scale);
        double zoom = DiagramViewport.NormalizeZoom(ZoomLevel);
        _panX = Bounds.Width / 2.0 - targetWorldX * zoom;
        _panY = Bounds.Height / 2.0 - targetWorldY * zoom;
        InvalidateVisual();
    }

    /// <summary>绘制带经典双端口标记的 UML 组件图组件框（Component）。</summary>
    private static void DrawUmlComponentBox(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        Rect r = ComputeShapeRect(node);
        Color accent = node.IsSelected ? Color.Parse("#1677FF") : TryParseColor(node.AccentColor, Color.Parse("#2F54EB"));
        IBrush bg = new SolidColorBrush(dark ? Color.Parse("#1E2430") : Color.Parse("#F0F5FF"));
        IPen pen = new Pen(new SolidColorBrush(accent), node.IsSelected ? 2.2 : 1.6);

        context.DrawRectangle(bg, pen, new Rect(r.X + 10, r.Y, r.Width - 10, r.Height), 4, 4);
        context.DrawRectangle(bg, pen, new Rect(r.X, r.Y + 14, 20, 12), 2, 2);
        context.DrawRectangle(bg, pen, new Rect(r.X, r.Y + 36, 20, 12), 2, 2);

        IBrush textBrush = new SolidColorBrush(dark ? Color.Parse("#F1F5F9") : Color.Parse("#111827"));
        FormattedText stereo = CreateText("«component»", 10, FontWeight.Medium, new SolidColorBrush(accent), r.Width - 28);
        FormattedText title = CreateText(node.Title, 12.5, FontWeight.Bold, textBrush, r.Width - 28);
        context.DrawText(stereo, new Point(r.X + 26, r.Y + 12));
        context.DrawText(title, new Point(r.X + 26, r.Y + 28));
    }

    /// <summary>绘制 UML 部署图三维立体节点立方体（Deployment Node）。</summary>
    private static void DrawUmlDeploymentCube(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        Rect r = ComputeShapeRect(node);
        const double depth = 14;
        Color accent = node.IsSelected ? Color.Parse("#1677FF") : TryParseColor(node.AccentColor, Color.Parse("#13C2C2"));
        IPen pen = new Pen(new SolidColorBrush(accent), node.IsSelected ? 2.2 : 1.6);
        IBrush frontFill = new SolidColorBrush(dark ? Color.Parse("#182B2E") : Color.Parse("#E6FFFB"));
        IBrush topFill = new SolidColorBrush(dark ? Color.Parse("#203A3E") : Color.Parse("#B5F5EC"));

        Rect front = new(r.X, r.Y + depth, r.Width - depth, r.Height - depth);
        context.DrawRectangle(frontFill, pen, front);

        StreamGeometry topFace = new();
        using (StreamGeometryContext g = topFace.Open())
        {
            g.BeginFigure(new Point(front.Left, front.Top), true);
            g.LineTo(new Point(front.Left + depth, r.Top));
            g.LineTo(new Point(r.Right, r.Top));
            g.LineTo(new Point(front.Right, front.Top));
            g.EndFigure(true);
        }

        StreamGeometry sideFace = new();
        using (StreamGeometryContext g = sideFace.Open())
        {
            g.BeginFigure(new Point(front.Right, front.Top), true);
            g.LineTo(new Point(r.Right, r.Top));
            g.LineTo(new Point(r.Right, r.Bottom - depth));
            g.LineTo(new Point(front.Right, front.Bottom));
            g.EndFigure(true);
        }

        context.DrawGeometry(topFill, pen, topFace);
        context.DrawGeometry(topFill, pen, sideFace);

        IBrush textBrush = new SolidColorBrush(dark ? Color.Parse("#F1F5F9") : Color.Parse("#00474F"));
        FormattedText title = CreateText(node.Title, 12.5, FontWeight.Bold, textBrush, front.Width - 16);
        context.DrawText(title, new Point(front.Center.X - title.Width / 2, front.Center.Y - title.Height / 2));
    }

    /// <summary>
    /// 将控件屏幕坐标映射为图纸世界坐标。
    /// </summary>
    /// <param name="screenPos">屏幕坐标。</param>
    /// <returns>世界坐标。</returns>
    private Point ScreenToWorld(Point screenPos)
    {
        double zoom = DiagramViewport.NormalizeZoom(ZoomLevel);
        return new Point((screenPos.X - _panX) / zoom, (screenPos.Y - _panY) / zoom);
    }

    /// <summary>
    /// 计算折线几何中点。
    /// </summary>
    /// <param name="points">顶点列表。</param>
    /// <returns>中点。</returns>
    private static Point ComputeMidPoint(List<Point> points)
    {
        int midIdx = points.Count / 2;
        Point a = points[Math.Max(0, midIdx - 1)];
        Point b = points[Math.Min(points.Count - 1, midIdx)];
        return new Point((a.X + b.X) / 2.0, (a.Y + b.Y) / 2.0);
    }

    /// <summary>
    /// 计算点到线段的最短距离。
    /// </summary>
    /// <param name="p">测试点。</param>
    /// <param name="a">线段起点。</param>
    /// <param name="b">线段终点。</param>
    /// <returns>最短距离。</returns>
    private static double DistancePointToSegment(Point p, Point a, Point b)
    {
        double vx = b.X - a.X;
        double vy = b.Y - a.Y;
        double lenSq = vx * vx + vy * vy;
        if (lenSq < 0.0001)
        {
            return double.Hypot(p.X - a.X, p.Y - a.Y);
        }

        double t = Math.Clamp(((p.X - a.X) * vx + (p.Y - a.Y) * vy) / lenSq, 0.0, 1.0);
        return double.Hypot(p.X - (a.X + t * vx), p.Y - (a.Y + t * vy));
    }

    /// <summary>
    /// 创建单行截断格式化文本对象。
    /// </summary>
    /// <param name="text">文本内容。</param>
    /// <param name="fontSize">字号。</param>
    /// <param name="weight">字重。</param>
    /// <param name="brush">画刷。</param>
    /// <param name="maxWidth">最大宽度。</param>
    /// <returns>格式化文本实例。</returns>
    private static FormattedText CreateText(string text, double fontSize, FontWeight weight, IBrush brush, double maxWidth)
    {
        return new FormattedText(
            text ?? string.Empty,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, weight),
            fontSize,
            brush)
        {
            MaxTextWidth = Math.Max(18, maxWidth),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis
        };
    }

    /// <summary>
    /// 安全解析十六进制颜色。
    /// </summary>
    /// <param name="rawColor">原始颜色文本。</param>
    /// <param name="fallback">默认颜色。</param>
    /// <returns>颜色结构。</returns>
    private static Color TryParseColor(string? rawColor, Color fallback)
    {
        return !string.IsNullOrWhiteSpace(rawColor) && Color.TryParse(rawColor, out Color parsed) ? parsed : fallback;
    }
}
