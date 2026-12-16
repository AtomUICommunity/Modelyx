namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示图纸上的自由图形、批注、包与分区框类型（完整对应 Toolbox 的 Free Symbols 与分组工具）。
/// </summary>
public enum DiagramAnnotationKind
{
    /// <summary>黄色折角自由便签注释框（Note）。</summary>
    Note = 0,

    /// <summary>图纸元数据标题块（Title，展示模型名、图纸名、版本与日期）。</summary>
    TitleBlock = 1,

    /// <summary>自由文本标注（Text）。</summary>
    FreeText = 2,

    /// <summary>模型包/子模块文件夹框（Package）。</summary>
    PackageBox = 3,

    /// <summary>架构分组区域框（Area / Zone）。</summary>
    ArchitectureArea = 4,

    /// <summary>外部文件附件对象（File Object）。</summary>
    FileObject = 5,

    /// <summary>自由矢量矩形（Rectangle）。</summary>
    Rectangle = 6,

    /// <summary>自由矢量圆角矩形（Rounded Rectangle）。</summary>
    RoundedRectangle = 7,

    /// <summary>自由矢量椭圆（Ellipse）。</summary>
    Ellipse = 8,

    /// <summary>自由矢量直线（Line）。</summary>
    Line = 9,

    /// <summary>自由矢量弧线/曲线（Arc）。</summary>
    Arc = 10,

    /// <summary>自由矢量多段折线（Polyline）。</summary>
    Polyline = 11,

    /// <summary>扩展元模型自定义对象图符（ExtendedObject）。</summary>
    ExtendedObject = 12
}
