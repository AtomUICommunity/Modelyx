namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示图纸上摆放的单个批注、自由矢量形状、包或架构分区框。
/// </summary>
public sealed class DiagramAnnotation
{
    /// <summary>
    /// 初始化图纸自由图形/批注实例。
    /// </summary>
    public DiagramAnnotation()
    {
    }

    /// <summary>获取或设置图形批注的全局稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置自由图形或批注类别。</summary>
    public DiagramAnnotationKind Kind { get; set; } = DiagramAnnotationKind.Note;

    /// <summary>获取或设置标题文本（包名、区域名、文件名或标题块主标题）。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>包图符指向的模型包，可在多张图纸上引用。</summary>
    public string? PackageId { get; set; }

    /// <summary>获取或设置正文内容（便签注释、自由文本或区域说明）。</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>获取或设置左上角水平坐标（逻辑像素）。</summary>
    public double X { get; set; }

    /// <summary>获取或设置左上角垂直坐标（逻辑像素）。</summary>
    public double Y { get; set; }

    /// <summary>获取或设置图形宽度（逻辑像素）。</summary>
    public double Width { get; set; } = 180;

    /// <summary>获取或设置图形高度（逻辑像素）。</summary>
    public double Height { get; set; } = 96;

    /// <summary>获取或设置填充色十六进制字符串（为空时使用对应图元默认底色）。</summary>
    public string? FillColor { get; set; }

    /// <summary>获取或设置描边色十六进制字符串。</summary>
    public string? StrokeColor { get; set; }

    /// <summary>
    /// 创建当前自由图形/批注的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public DiagramAnnotation Clone()
    {
        return new DiagramAnnotation
        {
            Id = Id,
            Kind = Kind,
            Title = Title,
            PackageId = PackageId,
            Text = Text,
            X = X,
            Y = Y,
            Width = Width,
            Height = Height,
            FillColor = FillColor,
            StrokeColor = StrokeColor
        };
    }
}
