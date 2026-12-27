namespace Modeling.Domain.Diagrams;

/// <summary>统一 ER 走线需要避开的前景卡片范围，排除背景容器、透明图形和线条。</summary>
public static class ErObstacles
{
    /// <summary>识别 ER 图上带实心内容区的实体或数据库视图，继承枢纽和流程图元不参与。</summary>
    /// <param name="kind">通用节点的图形类别。</param>
    /// <returns>卡片可能遮挡经过的关系线时为真。</returns>
    public static bool IsCard(DiagramSymbolKind kind) =>
        kind is DiagramSymbolKind.ConceptualEntity or DiagramSymbolKind.LogicalEntity or DiagramSymbolKind.DatabaseView;

    /// <summary>识别带底色的前景批注及封闭图形。空填充色使用图纸默认底色，透明填充允许线条穿过。</summary>
    /// <param name="kind">批注或自由图形的类别。</param>
    /// <param name="fill">图纸填充色，支持透明色名称及带透明度的十六进制写法。</param>
    /// <returns>需要为批注保留可见区域时为真。</returns>
    public static bool IsFilledForeground(DiagramAnnotationKind kind, string? fill) =>
        kind is (DiagramAnnotationKind.Note or DiagramAnnotationKind.TitleBlock or
            DiagramAnnotationKind.FileObject or DiagramAnnotationKind.ExtendedObject or
            DiagramAnnotationKind.Rectangle or DiagramAnnotationKind.RoundedRectangle or DiagramAnnotationKind.Ellipse) &&
        !string.Equals(fill, "Transparent", StringComparison.OrdinalIgnoreCase) &&
        !(fill is { Length: 9 } && fill.StartsWith("#00", StringComparison.Ordinal)) &&
        !(fill is { Length: 5 } && fill.StartsWith("#0", StringComparison.Ordinal));

    /// <summary>按模型快照收集本图的遮挡区域，供外键首次加点及 SVG 导出共用。画布拖动时另取当前预览矩形。</summary>
    /// <param name="diagram">待投影的图纸，非 ER 图无需避障。</param>
    /// <param name="tableBounds">按可见列数计算物理表的显示范围，单位为图纸逻辑像素。</param>
    /// <returns>包含连线两端在内的全部前景卡片矩形。端点由每条关系单独排除。</returns>
    public static (double X, double Y, double W, double H)[] FromDiagram(Diagram diagram,
        Func<TableSymbol, (double X, double Y, double W, double H)> tableBounds)
    {
        if (diagram.Kind is not (DiagramKind.ConceptualEr or DiagramKind.LogicalEr or DiagramKind.PhysicalEr)) return [];
        return [
            .. diagram.TableSymbols.Select(tableBounds),
            .. diagram.NodeSymbols.Where(s => IsCard(s.Kind)).Select(s => (s.X, s.Y, s.Width, s.Height)),
            .. diagram.Annotations.Where(a => IsFilledForeground(a.Kind, a.FillColor)).Select(a => (a.X, a.Y, a.Width, a.Height))
        ];
    }
}
