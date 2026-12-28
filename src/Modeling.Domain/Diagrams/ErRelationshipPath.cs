namespace Modeling.Domain.Diagrams;

/// <summary>按当前实体边界计算 ER 关系的可见路径，供画布、命中测试、打印和 SVG 共用。</summary>
public static class ErRelationshipPath
{
    // 给乌鸦脚、端点手柄和卡片圆角留出空间，单位为图纸逻辑像素。
    private const double CornerMargin = 10;

    /// <summary>判断连线图符是否为概念或逻辑 ER 图中的继承连线，需与普通关系共用正交规整和避障路由。</summary>
    /// <param name="diagram">连线所属的图纸。</param>
    /// <param name="edge">待判定的通用连线图符。</param>
    /// <returns>属于概念或逻辑图的继承主线或子分支时为真。</returns>
    public static bool IsErInheritance(Diagram diagram, DiagramEdgeSymbol edge) =>
        diagram.Kind is DiagramKind.ConceptualEr or DiagramKind.LogicalEr &&
        edge.StyleKind is "Inheritance" or "InheritanceLink";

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
    /// <param name="entities">同帧表、实体及前景图符的可见矩形，直线模式不参与避让。</param>
    /// <returns>从源边框到目标边框的有序顶点，首尾也是基数标记和重接手柄的位置。</returns>
    public static List<DiagramPoint> Visible((double X, double Y, double W, double H) source,
        (double X, double Y, double W, double H) target, bool self, bool direct,
        IReadOnlyList<DiagramPoint> bends, DiagramPoint? start, DiagramPoint? end, (int Index, int Count) lane = default,
        List<int>? insertIndices = null, (double X, double Y, double W, double H)[]? entities = null)
    {
        var manual = !direct && bends.Count > 0
            ? ManualRelationshipPath.Orthogonal(source, target, bends, start, end, insertIndices) : null;
        var path = manual ?? Automatic(source, target, self, direct, lane);
        var visible = direct || entities is not { Length: > 0 } ? path :
            ErObstacleRouter.Avoid(path, source, target, self, lane, entities);

        // 避让可能增减线段，不能再用原路径的段号访问折点。被遮住的手工点只在用户主动改线时替换。
        if (insertIndices != null && (manual == null || visible != manual))
        {
            insertIndices.Clear();
            int next = 0;
            for (int i = 0; i < visible.Count - 1; i++)
            {
                while (next < bends.Count && bends[next].X == visible[i].X && bends[next].Y == visible[i].Y) next++;
                insertIndices.Add(next);
            }
        }
        return visible;
    }

    /// <summary>只依据两个端点生成初始路径，所有正交分支在返回画布之前统一检查遮挡。</summary>
    /// <param name="source">源图符的可见边界。</param>
    /// <param name="target">目标图符的可见边界。</param>
    /// <param name="self">是否生成自引用环路。</param>
    /// <param name="direct">是否指定两端直连。</param>
    /// <param name="lane">平行线在图符边上的分布序号与数量。</param>
    /// <returns>未进行避让的可见顶点序列。</returns>
    private static List<DiagramPoint> Automatic((double X, double Y, double W, double H) source,
        (double X, double Y, double W, double H) target, bool self, bool direct, (int Index, int Count) lane)
    {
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
            // 拖动时卡片可能相接或部分重叠，此时从两张卡片外侧绕行，避免穿过重叠区域；兼容窄小的 ISA 枢纽。
            double sourceMargin = Math.Min(CornerMargin, source.W / 2);
            double targetMargin = Math.Min(CornerMargin, target.W / 2);
            double a = forward ? source.X + sourceMargin : source.X + source.W - sourceMargin;
            double b = forward ? target.X + target.W - targetMargin : target.X + targetMargin;
            double outer = Math.Min(source.Y, target.Y) - 32 - lane.Index * 24;
            return [Point(a, source.Y), Point(a, outer), Point(b, outer), Point(b, target.Y)];
        }

        double overlapMargin = Math.Min(CornerMargin, Math.Min(source.H, target.H) / 4);
        if (!direct && high - low >= 2 * overlapMargin + Math.Max(0, lane.Count - 1) * 12)
        {
            // 只依赖实时边界，避免预览使用移动前的绝对锚点，松手后端点再次跳动。
            double cross = (low + high) / 2 + Offset(lane, high - low);
            return [Point(from, cross), Point(to, cross)];
        }

        // 两个方向都留有空隙时，只需一个直角。按空间次序确定拐角，交换起终点也不会翻到另一侧。
        if (!direct && gapX >= 0 && gapY >= 0 && lane.Count < 2)
        {
            var left = forward ? source : target;
            var right = forward ? target : source;
            double x = right.X + right.W / 2, y = left.Y + left.H / 2;
            var a = Point(left.X + left.W, y);
            var b = Point(x, left.Y < right.Y ? right.Y : right.Y + right.H);
            return forward ? [a, Point(x, y), b] : [b, Point(x, y), a];
        }

        // 图符错开时在空隙中转弯。平行线的中间段也要分开，并给两端的基数符号预留直线长度。
        double offset = Offset(lane, Math.Min(source.H, target.H));
        double y1 = source.Y + source.H / 2 + offset, y2 = target.Y + target.H / 2 + offset;
        if (direct || y1 == y2) return [Point(from, y1), Point(to, y2)];
        double middle = (from + to) / 2 + Offset(lane, gap) / 2;
        return [Point(from, y1), Point(middle, y1), Point(middle, y2), Point(to, y2)];
    }

    /// <summary>在两端均能容纳的范围内，以中线为基准均分平行关系。</summary>
    /// <param name="lane">当前关系的零基序号及同组线条数。</param>
    /// <param name="span">可用于分布的边长或净距，单位为逻辑像素。</param>
    /// <returns>相对中线的有符号偏移，单条关系居中。</returns>
    internal static double Offset((int Index, int Count) lane, double span) =>
        lane.Count < 2 ? 0 : (lane.Index - (lane.Count - 1) / 2.0) *
            Math.Min(32, Math.Max(0, span - 2 * Math.Min(CornerMargin, span / 4)) / (lane.Count - 1));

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
