using System.ComponentModel;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Application.Sessions;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Shared;
using Modeling.Workbench.Canvas;
using Modeling.Workbench.Services;

namespace Modeling.Workbench.ViewModels;

/// <summary>协调图纸页面设置草稿、打印范围和分页预览。</summary>
public sealed partial class DiagramPrintViewModel : ObservableObject
{
    private const int RangePages = 1;
    private const int SelectedPages = 2;
    private readonly DocumentSession _session;
    private readonly IWorkbenchPlatformService? _platform;
    private readonly HashSet<int> _selectedPages = [];
    private string? _diagramId;
    private DiagramPageSetup? _loadedSetup;
    private DiagramDisplayPreferences _displayPreferences = new();
    private IReadOnlyList<CanvasShapeNode> _shapeNodes = [];
    private IReadOnlyList<CanvasGenericEdge> _genericEdges = [];
    private IReadOnlyList<DiagramSequenceFrame> _sequenceFrames = [];
    private DiagramPoint? _origin;
    private Rect? _allBounds;
    private Rect? _selectionBounds;
    private DateTimeOffset _openedAt;
    private string _location = string.Empty;
    private string _packageName = string.Empty;
    private bool _loading;

    /// <summary>创建工作台的打印设置与预览状态。</summary>
    /// <param name="session">拥有编辑目标图纸的文档会话。</param>
    /// <param name="platform">提供本地文件保存或浏览器下载；独立测试预览时可为空。</param>
    public DiagramPrintViewModel(DocumentSession session, IWorkbenchPlatformService? platform = null)
    {
        _session = session;
        _platform = platform;
        PropertyChanged += OnPreviewInputChanged;
    }

    /// <summary>获取页面设置与打印预览是否打开。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloseCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportPdfCommand))]
    private bool _isOpen;

    /// <summary>获取正在生成或保存 PDF 的状态。</summary>
    [ObservableProperty] private bool _isExporting;

    /// <summary>获取预览的图纸名称。</summary>
    [ObservableProperty] private string _diagramName = string.Empty;

    /// <summary>获取或设置按当前方向测量的纸张宽度，单位为毫米。</summary>
    [ObservableProperty] private decimal? _paperWidth;

    /// <summary>获取或设置按当前方向测量的纸张高度，单位为毫米。</summary>
    [ObservableProperty] private decimal? _paperHeight;

    /// <summary>获取或设置左边距，单位为毫米。</summary>
    [ObservableProperty] private decimal? _leftMargin;

    /// <summary>获取或设置右边距，单位为毫米。</summary>
    [ObservableProperty] private decimal? _rightMargin;

    /// <summary>获取或设置上边距，单位为毫米。</summary>
    [ObservableProperty] private decimal? _topMargin;

    /// <summary>获取或设置下边距，单位为毫米。</summary>
    [ObservableProperty] private decimal? _bottomMargin;

    /// <summary>获取或设置纸张方向。切换时旋转纸张和四个页边距。</summary>
    [ObservableProperty] private bool _landscape;

    /// <summary>获取或设置普通画布是否显示页分隔线。</summary>
    [ObservableProperty] private bool _showDelimiters;

    /// <summary>获取或设置页眉中的固定文字与打印变量。</summary>
    [ObservableProperty] private string? _headerTemplate;

    /// <summary>获取或设置页脚中的固定文字与打印变量。</summary>
    [ObservableProperty] private string? _footerTemplate;

    /// <summary>获取或设置页眉、页脚引用当前页时采用的格式。</summary>
    [ObservableProperty] private string? _pageNumberTemplate;

    /// <summary>获取或设置是否展开纸张文字编辑区。</summary>
    [ObservableProperty] private bool _showPageText;

    /// <summary>获取当前的变量工具栏是否用于编辑页码格式。</summary>
    [ObservableProperty] private bool _isEditingPageNumber;

    /// <summary>获取或设置打印范围的选择项。</summary>
    [ObservableProperty] private int _rangeIndex;

    /// <summary>获取或设置连续打印范围的起始页码。</summary>
    [ObservableProperty] private decimal? _rangeFrom = 1;

    /// <summary>获取或设置连续打印范围的结束页码。</summary>
    [ObservableProperty] private decimal? _rangeTo = 1;

    /// <summary>获取或设置固定打印比例，单位为百分比。</summary>
    [ObservableProperty] private decimal? _scalePercent = 100;

    /// <summary>获取或设置是否将图形缩小到指定页数内。</summary>
    [ObservableProperty] private bool _fitToPages;

    /// <summary>获取或设置适配的最大横向页数。</summary>
    [ObservableProperty] private decimal? _fitColumns = 1;

    /// <summary>获取或设置适配的最大纵向页数。</summary>
    [ObservableProperty] private decimal? _fitRows = 1;

    /// <summary>获取或设置固定比例下的页内居中。</summary>
    [ObservableProperty] private bool _centerInPages;

    /// <summary>获取或设置是否仅预览打开前选中的图形。</summary>
    [ObservableProperty] private bool _selectedSymbols;

    /// <summary>获取或设置是否使用黑白预览。</summary>
    [ObservableProperty] private bool _monochrome = true;

    /// <summary>获取或设置是否画出每页的实线打印边框。</summary>
    [ObservableProperty] private bool _printFrame = true;

    /// <summary>获取或设置是否画出裁切角线。</summary>
    [ObservableProperty] private bool _printCorners;

    /// <summary>获取或设置预览是否展开当前纸张的单页细节。</summary>
    [ObservableProperty] private bool _showPageDetail;

    /// <summary>获取预览当前选定的页码。</summary>
    [ObservableProperty] private int _currentPage = 1;

    /// <summary>获取正在预览的图纸节点快照。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasTableNode> _nodes = [];

    /// <summary>获取正在预览的图纸关系快照。</summary>
    [ObservableProperty] private IReadOnlyList<CanvasForeignKeyEdge> _edges = [];

    /// <summary>获取由当前比例、范围和纸张草稿生成的分页计划。</summary>
    [ObservableProperty] private DiagramPrintPlan? _plan;

    /// <summary>获取在总页数中纳入打印范围的页码。</summary>
    [ObservableProperty] private DiagramPrintSelection _selection = new(1, 0);

    /// <summary>获取页数、页码、比例和打印范围的状态提示。</summary>
    [ObservableProperty] private string _summary = string.Empty;

    /// <summary>获取设置验证或保存状态。</summary>
    [ObservableProperty] private string _status = string.Empty;

    /// <summary>获取图纸上是否有选中的可打印图形。</summary>
    public bool HasSelectedSymbols => _selectionBounds.HasValue;

    /// <summary>获取或选择打印全部使用页。</summary>
    public bool IncludesAllPages
    {
        get => RangeIndex == 0;
        set { if (value) RangeIndex = 0; }
    }

    /// <summary>获取或选择连续页码范围。</summary>
    public bool HasPageRange
    {
        get => RangeIndex == RangePages;
        set { if (value) RangeIndex = RangePages; }
    }

    /// <summary>获取或选择手动勾选打印页。</summary>
    public bool SelectsPages
    {
        get => RangeIndex == SelectedPages;
        set { if (value) RangeIndex = SelectedPages; }
    }

    /// <summary>获取可按整页和单页模式绘制的预览快照。草稿无有效页面时为空。</summary>
    public DiagramPrintPreviewState? Preview => Plan is { } plan
        ? new DiagramPrintPreviewState(plan, Selection, CurrentPage, Nodes, Edges, SelectedSymbols, Monochrome, PrintFrame, PrintCorners, ShowPageDetail)
        {
            DisplayPreferences = _displayPreferences,
            ShapeNodes = _shapeNodes,
            GenericEdges = _genericEdges,
            SequenceFrames = _sequenceFrames,
            PageText = string.IsNullOrEmpty(HeaderTemplate) && string.IsNullOrEmpty(FooterTemplate) ? null :
                new DiagramPrintPageText(HeaderTemplate ?? string.Empty, FooterTemplate ?? string.Empty, PageNumberTemplate ?? string.Empty, DiagramName,
                    _session.Document.DisplayName, _packageName, _location, WorkbenchViewModel.ShortModelKindCode(_session.Document.Kind), _openedAt)
        }
        : null;

    /// <summary>打开当前图纸，将已保存的设置复制到草稿并捕获本次预览图形。</summary>
    /// <param name="diagram">活动图纸。</param>
    /// <param name="nodes">当前图纸节点快照。</param>
    /// <param name="edges">当前图纸连线快照。</param>
    /// <param name="location">宿主能提供的模型文件路径或文件名。</param>
    /// <param name="shapes">当前工作台上的实体等通用节点快照。</param>
    /// <param name="genericEdges">实体关系等通用连线快照，包含当前两端的基数。</param>
    public void Open(Diagram diagram, IReadOnlyList<CanvasTableNode> nodes, IReadOnlyList<CanvasForeignKeyEdge> edges, string? location = null,
        IReadOnlyList<CanvasShapeNode>? shapes = null, IReadOnlyList<CanvasGenericEdge>? genericEdges = null)
    {
        _loading = true;
        _diagramId = diagram.Id;
        _loadedSetup = diagram.PageSetup;
        _displayPreferences = diagram.DisplayPreferences.Clone();
        _origin = diagram.PageOrigin?.Clone();
        _openedAt = DateTimeOffset.Now;
        _location = location ?? _session.FilePath ?? string.Empty;
        _packageName = diagram.PackageName ?? _session.Document.DisplayName;
        DiagramName = diagram.Name;
        Nodes = nodes;
        Edges = edges;
        _shapeNodes = shapes ?? [];
        _genericEdges = genericEdges ?? [];
        _sequenceFrames = [.. diagram.SequenceFrames];
        _allBounds = DiagramCanvasControl.MeasureSymbols(Nodes, Edges, selectedOnly: false, shapes: _shapeNodes,
            genericEdges: _genericEdges, preferences: _displayPreferences, sequenceFrames: _sequenceFrames);
        _selectionBounds = DiagramCanvasControl.MeasureSymbols(Nodes, Edges, selectedOnly: true, shapes: _shapeNodes, genericEdges: _genericEdges, preferences: _displayPreferences);
        OnPropertyChanged(nameof(HasSelectedSymbols));
        LoadDraft(DiagramPageSetup.ResolveDefaults(_loadedSetup));

        RangeIndex = 0;
        RangeFrom = 1;
        RangeTo = 1;
        CurrentPage = 1;
        ScalePercent = 100;
        FitToPages = false;
        FitColumns = 1;
        FitRows = 1;
        CenterInPages = false;
        SelectedSymbols = false;
        Monochrome = true;
        PrintFrame = true;
        PrintCorners = false;
        ShowPageDetail = false;
        ShowPageText = false;
        IsEditingPageNumber = false;
        _selectedPages.Clear();
        Status = string.Empty;
        IsOpen = true;
        _loading = false;
        RebuildPreview();
        RangeTo = Plan?.PageCount ?? 1;
        RefreshRangeMode();
    }

    /// <summary>关闭预览。只有已按保存按钮提交的设置写入图纸。</summary>
    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close()
    {
        ExportPdfCommand.Cancel();
        IsOpen = false;
        _diagramId = null;
        Nodes = [];
        Edges = [];
        _shapeNodes = [];
        _sequenceFrames = [];
        _genericEdges = [];
        Plan = null;
        OnPropertyChanged(nameof(Preview));
    }

    /// <summary>只有打印窗口打开时才占用关闭命令和 Escape 快捷键。</summary>
    /// <returns>打印窗口开启时返回 <c>true</c>。</returns>
    private bool CanClose() => IsOpen;

    /// <summary>检查当前选中的打印页是否可保存为文件。</summary>
    /// <returns>打开预览并存在可输出的页时为 <c>true</c>。</returns>
    private bool CanExportPdf() => _platform is not null && IsOpen && Plan is not null && Selection.Count > 0;

    /// <summary>将当次打印选中的页按原始顺序导出 PDF 文件，且不修改模型。</summary>
    /// <param name="cancellationToken">用户关闭预览或取消时请求停止生成。</param>
    [RelayCommand(CanExecute = nameof(CanExportPdf), IncludeCancelCommand = true)]
    private async Task ExportPdfAsync(CancellationToken cancellationToken)
    {
        if (Preview is not { } preview || _platform is null || preview.Selection.Count == 0)
        {
            return;
        }

        IsExporting = true;
        string title = DiagramName;
        string fileName = $"{WorkbenchViewModel.SanitizeFileName(title)}.pdf";
        Status = $"正在生成 {preview.Selection.Count} 页 PDF…";
        try
        {
            byte[] data = await DiagramPdfExporter.ExportAsync(preview, title, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            string? saved = await _platform.SaveBinaryFileAsync("保存打印 PDF", fileName, "pdf", "application/pdf", data);
            if (IsOpen)
            {
                Status = saved is null ? "已取消保存 PDF。" : $"已保存 {preview.Selection.Count} 页 · {saved}";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (IsOpen) Status = "已取消 PDF 导出。";
        }
        catch (Exception ex)
        {
            if (IsOpen) Status = $"无法导出 PDF。{ex.Message}";
        }
        finally
        {
            IsExporting = false;
        }
    }

    /// <summary>以单条模型命令提交草稿，允许从工作台撤销和重做。</summary>
    [RelayCommand]
    private void SavePageSetup()
    {
        if (_session.IsReadOnly)
        {
            Status = DocumentSession.ReadOnlyMessage;
            return;
        }
        DiagramPageSetup? draft = ReadDraft();
        if (draft is null || _diagramId is null)
        {
            Status = "请检查纸张尺寸、方向和页边距。";
            return;
        }

        Diagram? active = _session.Document.FindDiagram(_diagramId);
        if (active is not null && active.PageSetup == _loadedSetup
            && (draft == DiagramPageSetup.ResolveDefaults(_loadedSetup)
                || _session.TrySetDiagramPageSetup(_diagramId, _loadedSetup, draft)))
        {
            _loadedSetup = _session.Document.FindDiagram(_diagramId)?.PageSetup;
            Status = "页面设置已应用到当前图纸。";
            return;
        }

        Status = "图纸或页面设置已变化，请重新打开预览。";
    }

    /// <summary>将当前纸张尺寸设为 A4，保留所选方向和边距。</summary>
    [RelayCommand]
    private void UseA4() => SetPaperSize(210, 297);

    /// <summary>将当前纸张尺寸设为 Letter，保留所选方向和边距。</summary>
    [RelayCommand]
    private void UseLetter() => SetPaperSize(215.9m, 279.4m);

    /// <summary>选择总览里点击的页面，手动页范围模式下同时勾选或取消该页。</summary>
    /// <param name="page">由预览网格命中的页码。</param>
    [RelayCommand]
    private void ChoosePage(int page)
    {
        if (Plan is null || page < 1 || page > Plan.PageCount) return;
        CurrentPage = page;
        if (SelectsPages) ToggleCurrentPage();
    }

    /// <summary>向前翻一页，保留已勾选的页集合。</summary>
    [RelayCommand]
    private void PreviousPage() => CurrentPage = Math.Max(1, CurrentPage - 1);

    /// <summary>向后翻一页，在末页处保留当前位置。</summary>
    [RelayCommand]
    private void NextPage()
    {
        if (Plan is { } plan && CurrentPage < plan.PageCount)
        {
            CurrentPage++;
        }
    }

    /// <summary>在手动页范围模式下将当前页加入或移出打印集合。</summary>
    [RelayCommand]
    private void ToggleCurrentPage()
    {
        if (Plan is null || !SelectsPages) return;
        if (!_selectedPages.Add(CurrentPage)) _selectedPages.Remove(CurrentPage);
        RefreshSelection();
    }

    /// <summary>预览输入改变时同步重建布局和打印范围。</summary>
    /// <param name="sender">发生变化的状态对象。</param>
    /// <param name="args">变化的属性名。</param>
    private void OnPreviewInputChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_loading || !IsOpen) return;
        switch (args.PropertyName)
        {
            case nameof(Landscape):
                _loading = true;
                (PaperWidth, PaperHeight) = (PaperHeight, PaperWidth);
                (LeftMargin, TopMargin, RightMargin, BottomMargin) = Landscape
                    ? (TopMargin, RightMargin, BottomMargin, LeftMargin)
                    : (BottomMargin, LeftMargin, TopMargin, RightMargin);
                _loading = false;
                RebuildPreview();
                break;
            case nameof(RangeIndex):
                RefreshRangeMode();
                break;
            case nameof(RangeFrom) or nameof(RangeTo) or nameof(CurrentPage):
                RefreshSelection();
                break;
            case nameof(ShowPageText) when ShowPageText:
                ShowPageDetail = true;
                break;
            case nameof(Monochrome) or nameof(PrintFrame) or nameof(PrintCorners) or nameof(ShowPageDetail)
                or nameof(HeaderTemplate) or nameof(FooterTemplate) or nameof(PageNumberTemplate):
                OnPropertyChanged(nameof(Preview));
                break;
            case nameof(PaperWidth) or nameof(PaperHeight) or nameof(LeftMargin) or nameof(RightMargin)
                or nameof(TopMargin) or nameof(BottomMargin) or nameof(ShowDelimiters) or nameof(ScalePercent)
                or nameof(FitToPages) or nameof(FitColumns) or nameof(FitRows) or nameof(CenterInPages) or nameof(SelectedSymbols):
                RebuildPreview();
                break;
        }
    }

    /// <summary>通知三项互斥的范围选择和相关控制的可见状态。</summary>
    private void RefreshRangeMode()
    {
        OnPropertyChanged(nameof(IncludesAllPages));
        OnPropertyChanged(nameof(HasPageRange));
        OnPropertyChanged(nameof(SelectsPages));
        RefreshSelection();
    }

    /// <summary>按当前草稿和模式重新计算页面，校正失效的页码。</summary>
    private void RebuildPreview()
    {
        DiagramPageSetup? draft = ReadDraft();
        DiagramPrintPlan? previous = Plan;
        Plan = draft is null ? null : DiagramPrintPlan.Create(draft, _origin,
            SelectedSymbols ? _selectionBounds : _allBounds, AsPageNumber(ScalePercent, 100),
            FitToPages ? (AsPageNumber(FitColumns, 1), AsPageNumber(FitRows, 1)) : null, CenterInPages);

        _loading = true;
        if (Plan?.Grid != previous?.Grid || Plan?.PageSize != previous?.PageSize)
        {
            // 页号对应的空间变了，旧的手动勾选不再指向同一张纸。
            _selectedPages.Clear();
        }
        CurrentPage = Math.Clamp(CurrentPage, 1, Plan?.PageCount ?? 1);
        if (RangeTo == previous?.PageCount) RangeTo = Plan?.PageCount ?? 1;
        _loading = false;
        Status = Plan is null ? "请设置有效的纸张尺寸和页边距，确认图纸有可打印区域。" : string.Empty;
        RefreshSelection();
    }

    /// <summary>同步预览摘要和实际选中的打印页。</summary>
    private void RefreshSelection()
    {
        int count = Plan?.PageCount ?? 0;
        int from = AsPageNumber(RangeFrom, 0);
        int to = AsPageNumber(RangeTo, 0);
        bool hasValidRange = from > 0 && to >= from && to <= count;
        Selection = RangeIndex switch
        {
            RangePages => hasValidRange ? new DiagramPrintSelection(from, to) : new DiagramPrintSelection(1, 0),
            SelectedPages when count > 0 => new DiagramPrintSelection(0, 0, new HashSet<int>(_selectedPages)),
            _ => new DiagramPrintSelection(1, count)
        };
        Summary = Plan is null ? "暂无可预览的页面" :
            $"{Plan.Columns} 列 × {Plan.Rows} 行 · 第 {CurrentPage}/{count} 页 · {Plan.Scale:P0} · 已选 {Selection.Count} 页";
        if (count > 0 && HasPageRange && !hasValidRange)
        {
            Summary += " · 请输入有效的起止页码";
        }
        ExportPdfCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Preview));
    }

    /// <summary>将历史或缺省纸张设置换算为毫米草稿。</summary>
    /// <param name="setup">已经填补缺省值的页面设置。</param>
    private void LoadDraft(DiagramPageSetup setup)
    {
        DiagramPageMargins margins = setup.Margins!;
        PaperWidth = setup.PaperWidth!.Value * 0.0254m;
        PaperHeight = setup.PaperHeight!.Value * 0.0254m;
        LeftMargin = margins.Left * 0.0254m;
        RightMargin = margins.Right * 0.0254m;
        TopMargin = margins.Top * 0.0254m;
        BottomMargin = margins.Bottom * 0.0254m;
        Landscape = setup.IsLandscape == true;
        ShowDelimiters = setup.ShowPageDelimiters == true;
        HeaderTemplate = setup.HeaderTemplate;
        FooterTemplate = setup.FooterTemplate;
        PageNumberTemplate = setup.PageNumberTemplate;
    }

    /// <summary>验证并转换毫米草稿，使保存和预览共用同一份纸张设置。</summary>
    /// <returns>完整的页面设置，草稿尚无法打印时为空。</returns>
    private DiagramPageSetup? ReadDraft()
    {
        if (ToPaperUnits(PaperWidth) is not int width || ToPaperUnits(PaperHeight) is not int height
            || ToPaperUnits(LeftMargin) is not int left || ToPaperUnits(TopMargin) is not int top
            || ToPaperUnits(RightMargin) is not int right || ToPaperUnits(BottomMargin) is not int bottom
            || (width != height && Landscape != (width > height)))
        {
            return null;
        }
        var draft = new DiagramPageSetup(width, height, Landscape, new DiagramPageMargins(left, top, right, bottom), ShowDelimiters)
        {
            HeaderTemplate = string.IsNullOrEmpty(HeaderTemplate) ? null : HeaderTemplate,
            FooterTemplate = string.IsNullOrEmpty(FooterTemplate) ? null : FooterTemplate,
            PageNumberTemplate = string.IsNullOrEmpty(PageNumberTemplate) ? null : PageNumberTemplate
        };
        return draft.HasPrintableArea() ? draft : null;
    }

    /// <summary>按现有方向填充标准纸张尺寸并更新预览。</summary>
    /// <param name="width">纵向纸张的宽度，单位为毫米。</param>
    /// <param name="height">纵向纸张的高度，单位为毫米。</param>
    private void SetPaperSize(decimal width, decimal height)
    {
        _loading = true;
        (PaperWidth, PaperHeight) = Landscape ? (height, width) : (width, height);
        _loading = false;
        RebuildPreview();
    }

    /// <summary>将毫米转换为整数千分之一英寸，保留导入值的原有精度。</summary>
    /// <param name="length">毫米输入，可为空。</param>
    /// <returns>非负且可表示的打印单位数。</returns>
    private static int? ToPaperUnits(decimal? length) => length is >= 0 and <= int.MaxValue * 0.0254m
        ? (int)decimal.Round(length.Value / 0.0254m, MidpointRounding.AwayFromZero) : null;

    /// <summary>读取正整数页码、页数或百分比，并对缺省输入使用指定替代值。</summary>
    /// <param name="raw">控件提供的数值。</param>
    /// <param name="fallback">控件为空或超界时使用的替代值。</param>
    /// <returns>可用于分页的整数。</returns>
    private static int AsPageNumber(decimal? raw, int fallback) => raw is >= 1 and <= int.MaxValue
        && decimal.Truncate(raw.Value) == raw.Value ? (int)raw.Value : fallback;
}
