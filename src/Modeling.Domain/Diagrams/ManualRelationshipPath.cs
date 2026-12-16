namespace Modeling.Domain.Diagrams;

/// <summary>处理原生关系线保存的绝对端点及中间点，供画布、打印和 SVG 采用同一可见边界。</summary>
public static class ManualRelationshipPath
{
    /// <summary>保持物理坐标相对图符边长的比例，既支持源文件的边框端点，也支持位于图符内部的端点。</summary>
    public static DiagramPoint Reframe(DiagramPoint point, (double X, double Y, double W, double H) from,
        (double X, double Y, double W, double H) to) =>
        new(to.X + (point.X - from.X) * (from.W > 0 ? to.W / from.W : 1),
            to.Y + (point.Y - from.Y) * (from.H > 0 ? to.H / from.H : 1));

    /// <summary>构造线段并将实体内不可见的部分截到边框。保留重合顶点，确保拖拽手柄仍对应保存的折点。</summary>
    public static List<DiagramPoint> Visible((double X, double Y, double W, double H) source,
        (double X, double Y, double W, double H) target, IReadOnlyList<DiagramPoint> bends, DiagramPoint? start, DiagramPoint? end)
    {
        List<DiagramPoint> path = [start ?? new(source.X + source.W / 2, source.Y + source.H / 2),
            .. bends, end ?? new(target.X + target.W / 2, target.Y + target.H / 2)];
        Clip(path, source);
        path.Reverse();
        Clip(path, target);
        path.Reverse();
        return path;
    }

    private static void Clip(List<DiagramPoint> path, (double X, double Y, double W, double H) rect)
    {
        double right = rect.X + rect.W, bottom = rect.Y + rect.H;
        int outside = path.FindIndex(p => p.X < rect.X || p.X > right || p.Y < rect.Y || p.Y > bottom);
        if (outside <= 0) return;
        var inside = path[outside - 1];
        double dx = path[outside].X - inside.X, dy = path[outside].Y - inside.Y;
        double tx = dx == 0 ? double.PositiveInfinity : ((dx > 0 ? right : rect.X) - inside.X) / dx;
        double ty = dy == 0 ? double.PositiveInfinity : ((dy > 0 ? bottom : rect.Y) - inside.Y) / dy;
        double fraction = Math.Min(tx, ty);
        var boundary = new DiagramPoint(inside.X + dx * fraction, inside.Y + dy * fraction);
        for (int i = 0; i < outside; i++) path[i] = boundary;
    }
}
