namespace Modeling.Domain.Diagrams;

/// <summary>按当前实体边界计算 ER 关系的可见路径，供画布、命中测试、打印和 SVG 共用。</summary>
public static class ErRelationshipPath
{
    // 给乌鸦脚、端点手柄和卡片圆角留出空间，单位为图纸逻辑像素。
    private const double CornerMargin = 10;

    /// <summary>按图符对分配平行线位置。反向关系也占一个位置，改为手工折线时保留其位置，防止其他线条跳动。</summary>
    /// <param name="diagram">当前图纸，图符的顺序决定同组线条的排列顺序。</param>
    /// <returns>需要错开的连线图符标识及其从零开始的序号、同组总数。</returns>
    public static Dictionary<string, (int Index, int Count)> ParallelLanes(Diagram diagram)
    {
        IEnumerable<(string Id, string From, string To)> edges = diagram.Kind switch
        {
            DiagramKind.PhysicalEr => diagram.ForeignKeySymbols
                .Select(e => (e.Id, e.SourceTableSymbolId, e.TargetTableSymbolId)),
            DiagramKind.ConceptualEr or DiagramKind.LogicalEr => diagram.EdgeSymbols
                .Select(e => (e.Id, e.SourceNodeSymbolId, e.TargetNodeSymbolId)),
            _ => []
        };
        Dictionary<string, (int, int)> lanes = new(StringComparer.Ordinal);
        foreach (var group in edges.GroupBy(e => string.CompareOrdinal(e.From, e.To) < 0 ? (e.From, e.To) : (e.To, e.From)))
        {
            int count = group.Count();
            if (count < 2) continue;
            int index = 0;
            foreach (var edge in group) lanes[edge.Id] = (index++, count);
        }
        return lanes;
    }

    /// <summary>根据实际间距选取相对的边。仅有首尾锚点的原生线随实体重新布线，不改写图纸上的坐标。</summary>
    /// <param name="source">源图符当前可见矩形，单位为逻辑像素。</param>
    /// <param name="target">目标图符当前可见矩形，单位为逻辑像素。</param>
    /// <param name="self">两端是否指向同一个图符。</param>
    /// <param name="direct">是否显式要求直线，开启时暂时忽略手工折点。</param>
    /// <param name="bends">手工设置或从文件读取的中间折点，不包括首尾锚点。</param>
    /// <param name="start">文件中的起点锚点，可能已不在朝向目标的一边。</param>
    /// <param name="end">文件中的终点锚点，可能已不在朝向源的一边。</param>
    /// <param name="lane">同一对图符中当前线的序号和总数，默认表示单条关系。</param>
    /// <param name="insertIndices">可选的空列表，按可见线段顺序接收手工折点的插入下标。</param>
    /// <param name="entities">概念或逻辑图的实时实体范围，用于避让跨行或跨列的连线。手工编辑外键时不传。</param>
    /// <returns>从源边框到目标边框的有序顶点，首尾也是基数标记和重接手柄的位置。</returns>
    public static List<DiagramPoint> Visible((double X, double Y, double W, double H) source,
        (double X, double Y, double W, double H) target, bool self, bool direct,
        IReadOnlyList<DiagramPoint> bends, DiagramPoint? start, DiagramPoint? end, (int Index, int Count) lane = default,
        List<int>? insertIndices = null, (double X, double Y, double W, double H)[]? entities = null)
    {
        if (!direct && bends.Count > 0 &&
            ManualRelationshipPath.Orthogonal(source, target, bends, start, end, insertIndices) is { } manual)
            return self || bends.Count > 1 ? manual : AvoidEntities(manual, source, target, entities);
        if (self)
        {
            double right = source.X + source.W, outer = right + 32 + lane.Index * 24;
            double top = source.Y + source.H / 3, bottom = source.Y + 2 * source.H / 3;
            return [new(right, top), new(outer, top), new(outer, bottom), new(right, bottom)];
        }
        if (direct && lane.Count < 2)
            return [BorderToward(source, target), BorderToward(target, source)];

        // 只比较中心距离会使宽表上下排列时连到左右边。按边框净距选轴，竖向情况交换坐标复用同一算法。
        double gapX = Math.Max(target.X - (source.X + source.W), source.X - (target.X + target.W));
        double gapY = Math.Max(target.Y - (source.Y + source.H), source.Y - (target.Y + target.H));
        var originalSource = source;
        var originalTarget = target;
        bool vertical = gapY > gapX;
        if (vertical)
        {
            source = (source.Y, source.X, source.H, source.W);
            target = (target.Y, target.X, target.H, target.W);
        }

        /// <summary>将按水平走线计算的坐标还原为图纸坐标。</summary>
        /// <param name="along">沿出线方向所在轴的坐标。</param>
        /// <param name="across">沿连接边所在轴的坐标。</param>
        /// <returns>图纸上的可见顶点。</returns>
        DiagramPoint Point(double along, double across) => vertical ? new(across, along) : new(along, across);

        bool forward = source.X + source.W / 2 <= target.X + target.W / 2;
        double from = forward ? source.X + source.W : source.X;
        double to = forward ? target.X : target.X + target.W;
        double low = Math.Max(source.Y, target.Y), high = Math.Min(source.Y + source.H, target.Y + target.H);
        double gap = Math.Max(gapX, gapY);
        if (!direct && gap <= 0)
        {
            // 拖动时卡片可能相接或部分重叠，此时从两张卡片外侧绕行，避免穿过重叠区域。
            double a = forward ? source.X + CornerMargin : source.X + source.W - CornerMargin;
            double b = forward ? target.X + target.W - CornerMargin : target.X + CornerMargin;
            double outer = Math.Min(source.Y, target.Y) - 32 - lane.Index * 24;
            return [Point(a, source.Y), Point(a, outer), Point(b, outer), Point(b, target.Y)];
        }

        if (!direct && high - low >= 2 * CornerMargin + Math.Max(0, lane.Count - 1) * 12)
        {
            // 只依赖实时边界，避免预览使用移动前的绝对锚点，松手后端点再次跳动。
            double cross = (low + high) / 2 + Offset(lane, high - low);
            return AvoidEntities([Point(from, cross), Point(to, cross)], originalSource, originalTarget, entities);
        }

        // 两个方向都留有空隙时，只需一个直角。按空间次序确定拐角，交换起终点也不会翻到另一侧。
        if (!direct && gapX >= 0 && gapY >= 0 && lane.Count < 2)
        {
            var left = forward ? source : target;
            var right = forward ? target : source;
            double x = right.X + right.W / 2, y = left.Y + left.H / 2;
            var a = Point(left.X + left.W, y);
            var b = Point(x, left.Y < right.Y ? right.Y : right.Y + right.H);
            return AvoidEntities(forward ? [a, Point(x, y), b] : [b, Point(x, y), a],
                originalSource, originalTarget, entities);
        }

        // 图符错开时在空隙中转弯。平行线的中间段也要分开，并给两端的基数符号预留直线长度。
        double offset = Offset(lane, Math.Min(source.H, target.H));
        double y1 = source.Y + source.H / 2 + offset, y2 = target.Y + target.H / 2 + offset;
        if (direct || y1 == y2) return [Point(from, y1), Point(to, y2)];
        double middle = (from + to) / 2 + Offset(lane, gap) / 2;
        return [Point(from, y1), Point(middle, y1), Point(middle, y2), Point(to, y2)];
    }

    /// <summary>直连或单折线被第三个实体遮挡时，在两排或两列图符之间找一条无阻挡的通道。</summary>
    /// <param name="path">初选的正交路径。</param>
    /// <param name="source">源图符可见矩形。</param>
    /// <param name="target">目标图符可见矩形。</param>
    /// <param name="entities">本图实体矩形，不包含批注和背景图形。</param>
    /// <returns>优先保留原走线。没有可用通道时也保留原路，避免丢失连线。</returns>
    private static List<DiagramPoint> AvoidEntities(List<DiagramPoint> path,
        (double X, double Y, double W, double H) source, (double X, double Y, double W, double H) target,
        (double X, double Y, double W, double H)[]? entities)
    {
        if (entities is not { Length: >= 3 } || path.Count > 3) return path;

        /// <summary>检查各条横竖线段是否穿过其他表的内部，边框相切不视为穿表。</summary>
        /// <param name="points">待检查的正交顶点序列。</param>
        /// <returns>所有线段都在其他表外时为真。</returns>
        bool Clear(List<DiagramPoint> points)
        {
            foreach (var rect in entities)
            {
                if (rect == source || rect == target) continue;
                for (int i = 1; i < points.Count; i++)
                {
                    var a = points[i - 1];
                    var b = points[i];
                    if (Math.Max(a.X, b.X) > rect.X && Math.Min(a.X, b.X) < rect.X + rect.W &&
                        Math.Max(a.Y, b.Y) > rect.Y && Math.Min(a.Y, b.Y) < rect.Y + rect.H)
                        return false;
                }
            }
            return true;
        }

        if (Clear(path)) return path;
        // 保留已经在相对边上的端点。换边时偏向对端，避开居中的同行、同列直连线。
        bool down = target.Y > source.Y, right = target.X > source.X;
        double y1 = down ? source.Y + source.H : source.Y, y2 = down ? target.Y : target.Y + target.H;
        double x1 = right ? source.X + source.W : source.X, x2 = right ? target.X : target.X + target.W;
        if ((down ? y2 - y1 : y1 - y2) >= 40)
        {
            double a = path[0].Y == y1 ? path[0].X : source.X + source.W * (right ? .75 : .25);
            double b = path[^1].Y == y2 ? path[^1].X : target.X + target.W * (right ? .25 : .75);
            double y = (y1 + y2) / 2;
            List<DiagramPoint> across = [new(a, y1), new(a, y), new(b, y), new(b, y2)];
            if (a != b && Clear(across)) return across;
        }
        if ((right ? x2 - x1 : x1 - x2) >= 40)
        {
            double a = path[0].X == x1 ? path[0].Y : source.Y + source.H * (down ? .75 : .25);
            double b = path[^1].X == x2 ? path[^1].Y : target.Y + target.H * (down ? .25 : .75);
            double x = (x1 + x2) / 2;
            List<DiagramPoint> along = [new(x1, a), new(x, a), new(x, b), new(x2, b)];
            if (a != b && Clear(along)) return along;
        }
        return path;
    }

    /// <summary>在两端均能容纳的范围内，以中线为基准均分平行关系。</summary>
    /// <param name="lane">当前关系的零基序号及同组线条数。</param>
    /// <param name="span">可用于分布的边长或净距，单位为逻辑像素。</param>
    /// <returns>相对中线的有符号偏移，单条关系居中。</returns>
    private static double Offset((int Index, int Count) lane, double span) =>
        lane.Count < 2 ? 0 : (lane.Index - (lane.Count - 1) / 2.0) *
            Math.Min(32, Math.Max(0, span - 2 * CornerMargin) / (lane.Count - 1));

    /// <summary>显式直线模式下，将两中心连线截到本图符的边框。</summary>
    /// <param name="rect">需要计算端点的图符矩形。</param>
    /// <param name="other">连线另一端的图符矩形。</param>
    /// <returns>朝向另一端的边框交点，中心重合时返回中心。</returns>
    private static DiagramPoint BorderToward((double X, double Y, double W, double H) rect,
        (double X, double Y, double W, double H) other)
    {
        double x = rect.X + rect.W / 2, y = rect.Y + rect.H / 2;
        double dx = other.X + other.W / 2 - x, dy = other.Y + other.H / 2 - y;
        double scale = Math.Max(Math.Abs(dx) / Math.Max(.5, rect.W / 2), Math.Abs(dy) / Math.Max(.5, rect.H / 2));
        return scale == 0 ? new(x, y) : new(x + dx / scale, y + dy / scale);
    }
}
