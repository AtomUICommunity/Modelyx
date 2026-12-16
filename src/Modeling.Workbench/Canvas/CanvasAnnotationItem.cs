using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示提交给画布控件渲染的自由符号与批注视图投影（Note、TitleBlock、PackageBox、Area、矢量图形等）。
/// </summary>
public sealed class CanvasAnnotationItem
{
    /// <summary>
    /// 初始化画布自由符号与批注渲染项。
    /// </summary>
    public CanvasAnnotationItem()
    {
    }

    /// <summary>获取或设置自由符号稳定标识。</summary>
    public string AnnotationId { get; set; } = string.Empty;

    /// <summary>获取或设置自由符号类别。</summary>
    public DiagramAnnotationKind Kind { get; set; } = DiagramAnnotationKind.Note;

    /// <summary>获取或设置标题文本。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>获取或设置正文文本。</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>获取或设置左上角 X 坐标。</summary>
    public double X { get; set; }

    /// <summary>获取或设置左上角 Y 坐标。</summary>
    public double Y { get; set; }

    /// <summary>获取或设置宽度。</summary>
    public double Width { get; set; } = 180;

    /// <summary>获取或设置高度。</summary>
    public double Height { get; set; } = 96;

    /// <summary>获取或设置填充色十六进制字符串。</summary>
    public string FillColor { get; set; } = "#FFFBE6";

    /// <summary>获取或设置描边色十六进制字符串。</summary>
    public string StrokeColor { get; set; } = "#FAAD14";

    /// <summary>获取或设置当前是否处于选中状态。</summary>
    public bool IsSelected { get; set; }
}
