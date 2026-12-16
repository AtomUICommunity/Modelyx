using Avalonia;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace Modeling.Workbench.Canvas;

/// <summary>按打印选项输出带真实纸张尺寸的 PDF 文件。</summary>
internal static class DiagramPdfExporter
{
    private const double PointsPerPaperUnit = 72.0 / 1000;
    private const double PixelsPerPaperUnit = 216.0 / 1000;
    private const int MaximumRasterEdge = 4096;

    /// <summary>在渲染线程逐页生成 PDF，应用预览中的同一裁剪、方向和打印页选择。</summary>
    /// <param name="preview">导出开始时的打印快照。</param>
    /// <param name="title">PDF 标题。</param>
    /// <param name="cancellationToken">请求停止还未完成的导出。</param>
    /// <returns>可保存的完整 PDF 字节。</returns>
    public static async Task<byte[]> ExportAsync(DiagramPrintPreviewState preview, string title, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfZero(preview.Selection.Count);
        Size paper = preview.Plan.PaperSize;
        float widthInPoints = (float)(paper.Width * PointsPerPaperUnit);
        float heightInPoints = (float)(paper.Height * PointsPerPaperUnit);
        double pixelScale = Math.Min(PixelsPerPaperUnit, MaximumRasterEdge / Math.Max(paper.Width, paper.Height));
        PixelSize pixels = new(Math.Max(1, (int)Math.Ceiling(paper.Width * pixelScale)),
            Math.Max(1, (int)Math.Ceiling(paper.Height * pixelScale)));

        using var output = new MemoryStream();
        using SKDocument document = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata { Title = title, Creator = "Modelyx" })
            ?? throw new InvalidOperationException("当前宿主无法创建 PDF 文件。");
        var outputArea = new SKRect(0, 0, widthInPoints, heightInPoints);
        foreach (int page in preview.Selection.EnumeratePages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            using SKImage image = RenderPage(preview, page, pixels);
            SKCanvas canvas = document.BeginPage(widthInPoints, heightInPoints);
            canvas.DrawImage(image, outputArea);
            document.EndPage();
            // 导出多页大图时给 UI 和浏览器留出响应及取消的机会。
            await Task.Yield();
        }

        cancellationToken.ThrowIfCancellationRequested();
        document.Close();
        return output.ToArray();
    }

    /// <summary>把指定页绘制到纸张位图并交给 PDF 编码器。</summary>
    /// <param name="preview">包含图纸和打印选项的快照。</param>
    /// <param name="page">图纸内从 1 开始的原始页码。</param>
    /// <param name="pixels">当前纸张对应的位图尺寸。</param>
    /// <returns>由调用方释放的已渲染图片。</returns>
    private static SKImage RenderPage(DiagramPrintPreviewState preview, int page, PixelSize pixels)
    {
        using var bitmap = new RenderTargetBitmap(pixels, new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            DiagramPrintPageRenderer.DrawSheet(context, preview, page, new Rect(0, 0, pixels.Width, pixels.Height), showGuide: false);
        }

        using var encoded = new MemoryStream();
        bitmap.Save(encoded, PngBitmapEncoderOptions.Default);
        return SKImage.FromEncodedData(encoded.ToArray()) ?? throw new InvalidOperationException($"第 {page} 页的图形无法编码。");
    }
}
