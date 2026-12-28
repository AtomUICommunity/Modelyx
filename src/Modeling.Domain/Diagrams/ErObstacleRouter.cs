using Bounds = (double X, double Y, double W, double H);
using Box = (double Left, double Top, double Right, double Bottom);
using Step = (int X, int Y, bool Horizontal);

namespace Modeling.Domain.Diagrams;

/// <summary>只对被挡住的 ER 正交线寻找临时通道，实体移开后仍按原生锚点和手工折点显示。</summary>
internal static class ErObstacleRouter
{
    // 常规间距容纳乌鸦脚和关系名。拐弯代价使走线优先穿过连续的横向、纵向空隙。
    private const double Clearance = 20;
    private const double TurnCost = 32;

    /// <summary>保留畅通的路径。遇到遮挡先尝试两排表的中线，再沿障碍边界寻找转折较少的路径。</summary>
    /// <param name="path">画布当前帧的候选折线，可包含原生手工点和临时补角。</param>
    /// <param name="source">源图符可见矩形。</param>
    /// <param name="target">目标图符可见矩形。</param>
    /// <param name="self">是否为同一图符上的环路。</param>
    /// <param name="lane">同一对图符中平行线的序号与总数。</param>
    /// <param name="entities">同一坐标系的所有障碍矩形，允许包含两端图符。</param>
    /// <returns>安全的显示路径。端点被完全覆盖等无解情况下保留原线。</returns>
    internal static List<DiagramPoint> Avoid(List<DiagramPoint> path, Bounds source, Bounds target,
        bool self, (int Index, int Count) lane, Bounds[] entities)
    {
        // 热路径只扫描已有线段，不给每条可见关系建立网格。
        if (path.Count < 2 || (!self && source == target) || Clear(path, 1)) return path;
        double spacing = Clearance + lane.Index * Math.Min(10, 16d / Math.Max(1, lane.Count - 1));
        if (self)
        {
            foreach (double gap in new[] { spacing, 4 })
            {
                foreach (var loop in Loops(source, gap))
                    if (Clear(loop, 1)) return loop;
            }
            return path;
        }

        // 跨行、跨列时优先沿原端点出线，保持已有图纸的对齐方式。
        bool down = target.Y > source.Y, right = target.X > source.X;
        double y1 = down ? source.Y + source.H : source.Y, y2 = down ? target.Y : target.Y + target.H;
        double x1 = right ? source.X + source.W : source.X, x2 = right ? target.X : target.X + target.W;
        if ((down ? y2 - y1 : y1 - y2) >= 2 * Clearance)
        {
            double a = path[0].Y == y1 ? path[0].X : source.X + source.W * (right ? .75 : .25);
            double b = path[^1].Y == y2 ? path[^1].X : target.X + target.W * (right ? .25 : .75);
            double y = (y1 + y2) / 2 + ErRelationshipPath.Offset(lane, Math.Abs(y1 - y2)) / 2;
            List<DiagramPoint> across = [new(a, y1), new(a, y), new(b, y), new(b, y2)];
            if (a != b && Clear(across, Clearance)) return across;
        }
        if ((right ? x2 - x1 : x1 - x2) >= 2 * Clearance)
        {
            double a = path[0].X == x1 ? path[0].Y : source.Y + source.H * (down ? .75 : .25);
            double b = path[^1].X == x2 ? path[^1].Y : target.Y + target.H * (down ? .25 : .75);
            double x = (x1 + x2) / 2 + ErRelationshipPath.Offset(lane, Math.Abs(x1 - x2)) / 2;
            List<DiagramPoint> along = [new(x1, a), new(x, a), new(x, b), new(x2, b)];
            if (a != b && Clear(along, Clearance)) return along;
        }

        // 只将实际挡路的图符纳入搜索。每轮把新路径碰到的障碍全部加入，避免整张大图的横纵坐标做笛卡尔积。
        HashSet<Bounds> active = [source, target];
        foreach (double gap in new[] { spacing, 2 })
        {
            var candidate = path;
            while (true)
            {
                int previous = active.Count;
                foreach (var rect in entities)
                    if (rect != source && rect != target && Intersects(candidate, Expand(rect, gap))) active.Add(rect);
                if (!ReferenceEquals(candidate, path) && previous == active.Count) return candidate;
                candidate = Search(source, target, lane, active, gap);
                if (candidate == null) break;
            }
        }
        return path;

        /// <summary>端点允许贴边但不可折回表内，其余图符按给定间距逐段核对。</summary>
        /// <param name="points">拟显示的正交路径。</param>
        /// <param name="margin">线与障碍边界的最小间隔，单位为逻辑像素。</param>
        /// <returns>所有线段都畅通时为真。</returns>
        bool Clear(List<DiagramPoint> points, double margin)
        {
            // 拖动后旧折线的中间段可能重新穿过源表或目标表，首尾锚点的裁剪无法消除这种遮挡。
            if (points.Count > 2 && (Intersects(points, Expand(source, 0)) || Intersects(points, Expand(target, 0))))
                return false;
            foreach (var rect in entities)
                if (rect != source && rect != target && Intersects(points, Expand(rect, margin))) return false;
            return true;
        }
    }

    /// <summary>将实体向外扩展为禁行区。边界坐标直接用于网格，避免相邻浮点坐标相加后出现缝隙。</summary>
    /// <param name="rect">图符可见范围。</param>
    /// <param name="gap">四边统一留白，单位为逻辑像素。</param>
    /// <returns>扩展后的左右上下界。</returns>
    private static Box Expand(Bounds rect, double gap) =>
        (rect.X - gap, rect.Y - gap, rect.X + rect.W + gap, rect.Y + rect.H + gap);

    /// <summary>检测任意数量的横竖段，允许贴着已经留白的外边界行走。</summary>
    /// <param name="path">待检查的有序顶点。</param>
    /// <param name="box">已经留白的禁行区。</param>
    /// <returns>至少一段进入禁行区内部时为真。</returns>
    private static bool Intersects(List<DiagramPoint> path, Box box)
    {
        for (int i = 1; i < path.Count; i++)
            if (Crosses(box, path[i - 1].X, path[i - 1].Y, path[i].X, path[i].Y)) return true;
        return false;
    }

    /// <summary>以开区间测试正交线段与矩形的交叠，也能检测落在内部的零长段。</summary>
    /// <param name="box">障碍外框。</param>
    /// <param name="x1">首端横坐标。</param>
    /// <param name="y1">首端纵坐标。</param>
    /// <param name="x2">末端横坐标。</param>
    /// <param name="y2">末端纵坐标。</param>
    /// <returns>线段进入外框内部时为真。</returns>
    private static bool Crosses(Box box, double x1, double y1, double x2, double y2) =>
        Math.Max(x1, x2) > box.Left && Math.Min(x1, x2) < box.Right &&
        Math.Max(y1, y2) > box.Top && Math.Min(y1, y2) < box.Bottom;

    /// <summary>自引用的默认右侧被挡时，依次检查其它三边及缩短后的右侧。</summary>
    /// <param name="s">自引用所属图符。</param>
    /// <param name="gap">环路外伸距离。</param>
    /// <returns>带两个独立接点的候选环路。</returns>
    private static IEnumerable<List<DiagramPoint>> Loops(Bounds s, double gap)
    {
        double x1 = s.X + s.W / 3, x2 = s.X + 2 * s.W / 3;
        double y1 = s.Y + s.H / 3, y2 = s.Y + 2 * s.H / 3;
        yield return [new(s.X, y1), new(s.X - gap, y1), new(s.X - gap, y2), new(s.X, y2)];
        yield return [new(x1, s.Y), new(x1, s.Y - gap), new(x2, s.Y - gap), new(x2, s.Y)];
        double bottom = s.Y + s.H, right = s.X + s.W;
        yield return [new(x1, bottom), new(x1, bottom + gap), new(x2, bottom + gap), new(x2, bottom)];
        yield return [new(right, y1), new(right + gap, y1), new(right + gap, y2), new(right, y2)];
    }

    /// <summary>以障碍四边和端点中线为候选坐标，按路径长度和拐弯次数搜索。每个交点分别记录横向和纵向到达代价。</summary>
    /// <param name="source">源图符。</param>
    /// <param name="target">目标图符。</param>
    /// <param name="lane">平行线的分布位置。</param>
    /// <param name="active">当前已发现的障碍和两端图符，以免绕行时再穿回自身。</param>
    /// <param name="gap">本轮搜索的边框留白及端点伸出长度。</param>
    /// <returns>只含端点和实际转角的路径，当前留白下无解时为空。</returns>
    private static List<DiagramPoint>? Search(Bounds source, Bounds target, (int Index, int Count) lane,
        HashSet<Bounds> active, double gap)
    {
        var boxes = active.Select(rect => Expand(rect, gap)).ToArray();
        double sx = PortAxis(source.X, source.W, target.X, target.W, lane);
        double sy = PortAxis(source.Y, source.H, target.Y, target.H, lane);
        double tx = PortAxis(target.X, target.W, source.X, source.W, lane);
        double ty = PortAxis(target.Y, target.H, source.Y, source.H, lane);
        var xs = boxes.SelectMany(b => new[] { b.Left, b.Right }).Append(sx).Append(tx).Distinct().Order().ToArray();
        var ys = boxes.SelectMany(b => new[] { b.Top, b.Bottom }).Append(sy).Append(ty).Distinct().Order().ToArray();
        var starts = Ports(source, sx, sy);
        var ends = Ports(target, tx, ty);
        if (starts.Count == 0 || ends.Count == 0) return null;

        PriorityQueue<Step, double> queue = new();
        Dictionary<Step, (double Cost, Step Previous)> reached = [];
        foreach (var (point, port) in starts)
        {
            Step first = (point.X, point.Y, port.Horizontal);
            reached[first] = (port.Cost, first);
            queue.Enqueue(first, port.Cost);
        }

        double best = double.PositiveInfinity;
        Step finish = default;
        while (queue.TryDequeue(out var step, out double cost) && cost < best)
        {
            if (cost > reached[step].Cost) continue;
            if (ends.TryGetValue((step.X, step.Y), out var end))
            {
                double total = cost + end.Cost + (end.Horizontal == step.Horizontal ? 0 : TurnCost);
                if (total < best) (best, finish) = (total, step);
            }
            Visit((step.X - 1, step.Y, true));
            Visit((step.X + 1, step.Y, true));
            Visit((step.X, step.Y - 1, false));
            Visit((step.X, step.Y + 1, false));

            /// <summary>只扩展相邻横竖交点，再次到达同一方向时仅保留较短的前驱。</summary>
            /// <param name="next">相邻坐标下标及行进方向，越过最外侧通道时停止扩展。</param>
            void Visit(Step next)
            {
                if ((uint)next.X >= xs.Length || (uint)next.Y >= ys.Length) return;
                double x = xs[step.X], y = ys[step.Y], nx = xs[next.X], ny = ys[next.Y];
                double distance = cost + Math.Abs(nx - x) + Math.Abs(ny - y) + (next.Horizontal == step.Horizontal ? 0 : TurnCost);
                if (distance >= best || reached.TryGetValue(next, out var old) && old.Cost <= distance) return;
                foreach (var box in boxes)
                    if (Crosses(box, x, y, nx, ny)) return;
                reached[next] = (distance, step);
                queue.Enqueue(next, distance);
            }
        }
        if (double.IsPositiveInfinity(best)) return null;

        // 从目标回溯，仅在行进方向变化处生成折点，避免画布出现多余的绿色编辑手柄。
        var last = ends[(finish.X, finish.Y)];
        List<DiagramPoint> result = [last.Tip];
        bool horizontal = last.Horizontal;
        while (true)
        {
            if (horizontal != finish.Horizontal) result.Add(new(xs[finish.X], ys[finish.Y]));
            horizontal = finish.Horizontal;
            var previous = reached[finish].Previous;
            if (finish == previous) break;
            finish = previous;
        }
        result.Add(starts[(finish.X, finish.Y)].Tip);
        result.Reverse();
        return result;

        /// <summary>从每条可用通道垂直接入表边。边中央被挡时允许沿边滑动，避开卡片圆角。</summary>
        /// <param name="rect">正在分配端点的图符。</param>
        /// <param name="cx">上下边理想出线横坐标。</param>
        /// <param name="cy">左右边理想出线纵坐标。</param>
        /// <returns>以留白外侧交点为键，记录图符边上的端点、方向与偏离理想位置的代价。</returns>
        Dictionary<(int X, int Y), (DiagramPoint Tip, bool Horizontal, double Cost)> Ports(Bounds rect, double cx, double cy)
        {
            Dictionary<(int, int), (DiagramPoint, bool, double)> ports = [];
            var frame = Expand(rect, gap);
            int left = Array.IndexOf(xs, frame.Left), right = Array.IndexOf(xs, frame.Right);
            int top = Array.IndexOf(ys, frame.Top), bottom = Array.IndexOf(ys, frame.Bottom);
            // 小尺寸图符（如 ISA 继承枢纽）按四分之一边长收窄留白，避免候选端口全部被角部边距过滤。
            double marginX = Math.Min(10, rect.W / 4);
            double marginY = Math.Min(10, rect.H / 4);
            for (int i = left + 1; i < right; i++)
            {
                if (xs[i] < rect.X + marginX || xs[i] > rect.X + rect.W - marginX) continue;
                Add(i, top, new(xs[i], rect.Y), false);
                Add(i, bottom, new(xs[i], rect.Y + rect.H), false);
            }
            for (int i = top + 1; i < bottom; i++)
            {
                if (ys[i] < rect.Y + marginY || ys[i] > rect.Y + rect.H - marginY) continue;
                Add(left, i, new(rect.X, ys[i]), true);
                Add(right, i, new(rect.X + rect.W, ys[i]), true);
            }
            return ports;

            /// <summary>端点到外侧交点之间必须完整可见，避免让基数符号落入邻表。</summary>
            /// <param name="i">交点所在列。</param>
            /// <param name="j">交点所在行。</param>
            /// <param name="tip">图符边框上的实际连接位置。</param>
            /// <param name="side">左右边水平引出为真，上下边竖向引出为假。</param>
            void Add(int i, int j, DiagramPoint tip, bool side)
            {
                foreach (var box in boxes)
                    if (box != frame && Crosses(box, tip.X, tip.Y, xs[i], ys[j])) return;
                ports[(i, j)] = (tip, side, Math.Abs(side ? tip.Y - cy : tip.X - cx) * .25);
            }
        }
    }

    /// <summary>同排或同列被挡时，出线位置向对端靠拢四分之一边长，减少从长边中央绕回造成的多余折角。</summary>
    /// <param name="origin">当前图符在此轴的起点。</param>
    /// <param name="span">当前图符的边长。</param>
    /// <param name="other">对端图符在此轴的起点。</param>
    /// <param name="length">对端图符的边长。</param>
    /// <param name="lane">平行关系的分布位置。</param>
    /// <returns>按两图符相对位置和关系序号确定的出线坐标。</returns>
    private static double PortAxis(double origin, double span, double other, double length, (int Index, int Count) lane)
    {
        double fraction = other >= origin + span ? .75 : other + length <= origin ? .25 : .5;
        return origin + fraction * span + ErRelationshipPath.Offset(lane, fraction == .5 ? span : span / 2);
    }
}
