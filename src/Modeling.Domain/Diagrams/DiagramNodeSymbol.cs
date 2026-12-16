namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示图纸上的通用模型对象图形符号（用于 CDM 实体、LDM 实体、PDM 视图、BPM 流程节点、OOM 类与项目文档），
/// 独立于底层领域对象保存几何坐标与视觉配置。
/// </summary>
public sealed class DiagramNodeSymbol
{
    /// <summary>
    /// 初始化通用图纸节点符号实例。
    /// </summary>
    public DiagramNodeSymbol()
    {
    }

    /// <summary>
    /// 获取或设置节点图形符号的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置所绑定的领域对象稳定标识（如 ConceptualEntity.Id、BpmNode.Id、OomClassifier.Id 等）。
    /// </summary>
    public string ModelObjectId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置该节点在画布上的图形记法类别。
    /// </summary>
    public DiagramSymbolKind Kind { get; set; } = DiagramSymbolKind.ConceptualEntity;

    /// <summary>
    /// 获取或设置左上角水平坐标（逻辑像素）。
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// 获取或设置左上角垂直坐标（逻辑像素）。
    /// </summary>
    public double Y { get; set; }

    /// <summary>
    /// 获取或设置节点宽度（逻辑像素）。
    /// </summary>
    public double Width { get; set; } = 220;

    /// <summary>
    /// 获取或设置节点高度（逻辑像素）。
    /// </summary>
    public double Height { get; set; } = 120;

    /// <summary>原生时序图的生命线终点相对对象框顶部的纵向距离；未知时为空。</summary>
    public double? SequenceLifelineEndOffset { get; set; }

    /// <summary>
    /// 获取或设置可选强调色（十六进制 RGB）。
    /// </summary>
    public string? AccentColor { get; set; }

    /// <summary>原生 BPM 图符类，区分泳道、参与方和消息格式的具体记法。</summary>
    public string? NativeSymbolType { get; set; }

    /// <summary>文件及扩展对象图符的源文件图标、字体、描边和画刷设置，独立于可编辑的矩形与填色。</summary>
    public Dictionary<string, string>? NativeAppearance { get; set; }

    /// <summary>嵌套图形的父图符标识；消息格式图形的父级可以是边。</summary>
    public string? ParentSymbolId { get; set; }

    /// <summary>
    /// 创建当前通用节点符号的深拷贝副本。
    /// </summary>
    /// <returns>独立节点符号副本。</returns>
    public DiagramNodeSymbol Clone()
    {
        return new DiagramNodeSymbol
        {
            NativeSymbolType = NativeSymbolType,
            NativeAppearance = NativeAppearance is null ? null : new(NativeAppearance),
            ParentSymbolId = ParentSymbolId,
            Id = Id,
            ModelObjectId = ModelObjectId,
            Kind = Kind,
            X = X,
            Y = Y,
            Width = Width,
            Height = Height,
            SequenceLifelineEndOffset = SequenceLifelineEndOffset,
            AccentColor = AccentColor
        };
    }
}
