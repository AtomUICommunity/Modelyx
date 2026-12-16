using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Modeling.Workbench.Canvas;

/// <summary>绘制打印页总览与可打印区域裁剪后的单页纸张。</summary>
public sealed class DiagramPrintPreviewControl : Control
{
    /// <summary>定义页面预览使用的投影快照。</summary>
    public static readonly StyledProperty<DiagramPrintPreviewState?> PreviewProperty =
        AvaloniaProperty.Register<DiagramPrintPreviewControl, DiagramPrintPreviewState?>(nameof(Preview));

    /// <summary>定义用户点击预览网格时执行的页码选择命令。</summary>
    public static readonly StyledProperty<ICommand?> ChoosePageCommandProperty =
        AvaloniaProperty.Register<DiagramPrintPreviewControl, ICommand?>(nameof(ChoosePageCommand));

    private static readonly IPen PaperOutline = new Pen(new SolidColorBrush(Color.Parse("#A2AFC1")), 1);
    private static readonly IPen PageOutline = new Pen(new SolidColorBrush(Color.Parse("#425870")), 1);
    private static readonly IPen SelectedOutline = new Pen(new SolidColorBrush(Color.Parse("#1677FF")), 2);
    private static readonly IBrush ExcludedOverlay = new SolidColorBrush(Color.FromArgb(92, 194, 204, 218));

    /// <summary>注册需要重绘预览的属性。</summary>
    static DiagramPrintPreviewControl() => AffectsRender<DiagramPrintPreviewControl>(PreviewProperty);

    /// <summary>获取或设置当前打印投影快照。</summary>
    public DiagramPrintPreviewState? Preview
    {
        get => GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    /// <summary>获取或设置接受从 1 开始的页码的命令。</summary>
    public ICommand? ChoosePageCommand
    {
        get => GetValue(ChoosePageCommandProperty);
        set => SetValue(ChoosePageCommandProperty, value);
    }

    /// <summary>根据视图模式绘制页网格或单页，复用工作台的表和关系绘制规则。</summary>
    /// <param name="context">预览控件的绘图上下文。</param>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (Preview is not { } preview || Bounds.Width <= 24 || Bounds.Height <= 24) return;

        if (preview.ShowDetail)
            DrawPage(context, preview);
        else
            DrawGrid(context, preview);
    }

    /// <summary>将总览中点击的单元格换算为可翻阅或选择的页码。</summary>
    /// <param name="e">点按预览的事件。</param>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Preview is not { ShowDetail: false } preview || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        Rect fitted = Fit(preview.Plan.Grid.Size);
        Point position = e.GetPosition(this);
        if (!fitted.Contains(position)) return;

        int column = Math.Min(preview.Plan.Columns - 1, (int)((position.X - fitted.X) / fitted.Width * preview.Plan.Columns));
        int row = Math.Min(preview.Plan.Rows - 1, (int)((position.Y - fitted.Y) / fitted.Height * preview.Plan.Rows));
        int page = row * preview.Plan.Columns + column + 1;
        if (ChoosePageCommand?.CanExecute(page) == true)
        {
            ChoosePageCommand.Execute(page);
            e.Handled = true;
        }
    }

    /// <summary>绘制全部使用页及选中范围，保持跨页的图形在连续坐标中可见。</summary>
    /// <param name="context">视口中的绘图上下文。</param>
    /// <param name="preview">需要绘制的分页网格和标记。</param>
    private void DrawGrid(DrawingContext context, DiagramPrintPreviewState preview)
    {
        DiagramPrintPlan plan = preview.Plan;
        Rect fitted = Fit(plan.Grid.Size);
        context.DrawRectangle(Brushes.White, PaperOutline, fitted);
        DiagramPrintPageRenderer.DrawDiagram(context, preview, plan.Grid, fitted);

        double cellWidth = fitted.Width / plan.Columns;
        double cellHeight = fitted.Height / plan.Rows;
        // 数百页的图纸在小窗口中只绘制能分辨的分页线，保留任一页的定位能力。
        int columnStride = Math.Max(1, (int)Math.Min(plan.Columns, Math.Ceiling(6 / cellWidth)));
        int rowStride = Math.Max(1, (int)Math.Min(plan.Rows, Math.Ceiling(6 / cellHeight)));
        for (long column = columnStride; column < plan.Columns; column += columnStride)
        {
            double x = fitted.X + column * cellWidth;
            context.DrawLine(PaperOutline, new Point(x, fitted.Y), new Point(x, fitted.Bottom));
        }
        for (long row = rowStride; row < plan.Rows; row += rowStride)
        {
            double y = fitted.Y + row * cellHeight;
            context.DrawLine(PaperOutline, new Point(fitted.X, y), new Point(fitted.Right, y));
        }

        if (plan.PageCount <= 240)
        {
            for (int page = 1; page <= plan.PageCount; page++)
            {
                Rect tile = PreviewCell(fitted, cellWidth, cellHeight, plan.Columns, page);
                if (!preview.Selection.Includes(page))
                    context.FillRectangle(ExcludedOverlay, tile);
                else if (preview.ShowFrame)
                    context.DrawRectangle(null, PageOutline, tile);
            }
        }
        context.DrawRectangle(null, SelectedOutline, PreviewCell(fitted, cellWidth, cellHeight, plan.Columns, preview.Page));
    }

    /// <summary>按纸面显示当前页，并用可打印范围裁剪跨页图形。</summary>
    /// <param name="context">视口中的绘图上下文。</param>
    /// <param name="preview">单页内容和打印选项。</param>
    private void DrawPage(DrawingContext context, DiagramPrintPreviewState preview)
    {
        Rect paper = Fit(preview.Plan.PaperSize);
        DiagramPrintPageRenderer.DrawSheet(context, preview, preview.Page, paper, showGuide: true);
        context.DrawRectangle(null, PaperOutline, paper);
    }

    /// <summary>将预览几何等比放入控件并保留两侧空白。</summary>
    /// <param name="size">待显示的世界或纸张尺寸。</param>
    /// <returns>在控件中居中的预览矩形。</returns>
    private Rect Fit(Size size)
    {
        double scale = Math.Min(Math.Max(1, Bounds.Width - 24) / size.Width, Math.Max(1, Bounds.Height - 24) / size.Height);
        double width = size.Width * scale;
        double height = size.Height * scale;
        return new Rect((Bounds.Width - width) / 2, (Bounds.Height - height) / 2, width, height);
    }

    /// <summary>取得打印范围中某个页码在总览中的矩形。</summary>
    /// <param name="grid">总览所在的屏幕矩形。</param>
    /// <param name="width">单页在屏幕上的宽度。</param>
    /// <param name="height">单页在屏幕上的高度。</param>
    /// <param name="columns">总览的横向页数。</param>
    /// <param name="page">从 1 开始的页码。</param>
    /// <returns>该页的预览矩形。</returns>
    private static Rect PreviewCell(Rect grid, double width, double height, int columns, int page) =>
        new(grid.X + (page - 1) % columns * width, grid.Y + (page - 1) / columns * height, width, height);
}
