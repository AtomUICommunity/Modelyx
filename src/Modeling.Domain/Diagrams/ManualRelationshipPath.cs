namespace Modeling.Domain.Diagrams;

/// <summary>处理原生关系线保存的绝对端点及中间点，供画布、打印和 SVG 采用同一可见边界。</summary>
public static class ManualRelationshipPath
{
    /// <summary>保持物理坐标相对图符边长的比例，既支持源文件的边框端点，也支持位于图符内部的端点。</summary>
    public static DiagramPoint Reframe(DiagramPoint point, (double X, double Y, double W, double H) from,
        (double X, double Y, double W, double H) to) =>
        new(to.X + (point.X - from.X) * (from.W > 0 ? to.W / from.W : 1),
            to.Y + (point.Y - from.Y) * (from.H > 0 ? to.H / from.H : 1));

    /// <summary>沿已存折点重建正交线。移动图符时沿边滑动端点，必要时补临时直角，不向模型添加折点。</summary>
    /// <param name="source">移动或缩放后的源图符矩形。</param>
    /// <param name="target">移动或缩放后的目标图符矩形。</param>
    /// <param name="bends">图纸中按源至目标顺序保存的折点，只读使用。</param>
    /// <param name="start">源图符原生锚点，用于判断原出线方向。</param>
    /// <param name="end">目标图符原生锚点，用于判断原入线方向。</param>
    /// <param name="insertIndices">需要编辑时，记录每个可见段在原折点序列中的插入位置。</param>
    /// <returns>正交顶点。两端图符已覆盖全部折点时返回空引用，由调用方按当前边界自动走线。</returns>
    internal static List<DiagramPoint>? Orthogonal((double X, double Y, double W, double H) source,
        (double X, double Y, double W, double H) target, IReadOnlyList<DiagramPoint> bends,
        DiagramPoint? start, DiagramPoint? end, List<int>? insertIndices)
    {
        int first = 0, last = bends.Count - 1;
        while (first <= last && Contains(source, bends[first])) first++;
        while (last >= first && Contains(target, bends[last])) last--;
        if (first > last) return null;

        var head = Approach(source, bends[first], start, first < last ? bends[first + 1] : null);
        var tail = Approach(target, bends[last], end, first < last ? bends[last - 1] : null);
        if (first == last && head.Corner != null && tail.Corner != null)
        {
            // 当折点被拖到两张表的同一侧时，从两条同侧边出线，不能沿同一段走出去又原路折回。
            var bend = bends[first];
            bool outsideX = bend.X < Math.Min(source.X, target.X) || bend.X > Math.Max(source.X + source.W, target.X + target.W);
            bool outsideY = bend.Y < Math.Min(source.Y, target.Y) || bend.Y > Math.Max(source.Y + source.H, target.Y + target.H);
            head = Approach(source, bend, start, null, outsideX);
            tail = Approach(target, bend, end, null, !outsideY);
        }
        List<DiagramPoint> path = [head.Port];

        /// <summary>去掉零长段，同时保留可见段到原折点序列的对应关系。</summary>
        /// <param name="point">下一个原始或临时顶点。</param>
        /// <param name="index">在此段新增手工折点时应使用的原始下标。</param>
        void Append(DiagramPoint point, int index)
        {
            if (point.X == path[^1].X && point.Y == path[^1].Y) return;
            path.Add(point);
            insertIndices?.Add(index);
        }

        if (head.Corner != null) Append(head.Corner, first);
        Append(bends[first], first);
        for (int i = first + 1; i <= last; i++)
        {
            var a = path[^1];
            var b = bends[i];
            if (a.X != b.X && a.Y != b.Y)
            {
                // 拖动一个手工点时相邻段可能同时变斜，按上一段方向交替转弯。
                bool horizontal = path.Count > 1 && path[^2].X == a.X;
                Append(horizontal ? new(b.X, a.Y) : new(a.X, b.Y), i);
            }
            Append(b, i);
        }
        if (tail.Corner != null) Append(tail.Corner, last + 1);
        Append(tail.Port, last + 1);
        return path;
    }

    /// <summary>判断图符是否遮住折点，包含边框上无法显示独立线段的点。</summary>
    /// <param name="rect">图符可见矩形。</param>
    /// <param name="point">待判断的原始折点。</param>
    /// <returns>折点位于图符内部或边界时为真。</returns>
    private static bool Contains((double X, double Y, double W, double H) rect, DiagramPoint point) =>
        point.X >= rect.X && point.X <= rect.X + rect.W && point.Y >= rect.Y && point.Y <= rect.Y + rect.H;

    /// <summary>从实体边框垂直接到相邻折点。折点在斜对角时，沿原出线方向补一个直角。</summary>
    /// <param name="rect">当前实体的显示边界。</param>
    /// <param name="bend">从实体向外的第一个可见折点。</param>
    /// <param name="anchor">文件里的原生端点，可能已因移动而不在边框上。</param>
    /// <param name="next">与该折点相邻的下一个手工点，单折线为空。</param>
    /// <param name="horizontalExit">单个折点同时位于两个图符的斜对角时指定出线方向。</param>
    /// <returns>边框上的连接点和可选的临时转角，坐标均为图纸逻辑像素。</returns>
    private static (DiagramPoint Port, DiagramPoint? Corner) Approach(
        (double X, double Y, double W, double H) rect, DiagramPoint bend, DiagramPoint? anchor,
        DiagramPoint? next, bool? horizontalExit = null)
    {
        double right = rect.X + rect.W, bottom = rect.Y + rect.H;
        double x = bend.X < rect.X ? rect.X : right, y = bend.Y < rect.Y ? rect.Y : bottom;
        if (bend.Y >= rect.Y && bend.Y <= bottom) return (new(x, bend.Y), null);
        if (bend.X >= rect.X && bend.X <= right) return (new(bend.X, y), null);

        // 原有中间段横向时从侧边引出、竖向时从上下边引出，保持折点处的转向。
        if (next != null && (next.X == bend.X || next.Y == bend.Y)) horizontalExit = next.Y == bend.Y;
        bool horizontal = horizontalExit ?? (anchor == null ? Math.Abs(bend.X - x) >= Math.Abs(bend.Y - y) :
            Math.Min(Math.Abs(anchor.X - rect.X), Math.Abs(anchor.X - right)) <=
            Math.Min(Math.Abs(anchor.Y - rect.Y), Math.Abs(anchor.Y - bottom)));
        if (horizontal)
        {
            double row = rect.Y + rect.H / 2;
            return (new(x, row), new(bend.X, row));
        }
        double column = rect.X + rect.W / 2;
        return (new(column, y), new(column, bend.Y));
    }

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
