#:project ../src/Modeling.Application/Modeling.Application.csproj
// dotnet run --file tests/IssueRelationRouting.cs -p:BuildInParallel=false
using System.Globalization;
using System.Xml.Linq;
using Modeling.Application.Export;
using Modeling.Application.Sessions;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;

var patient = new DiagramNodeSymbol { Id = "p", ModelObjectId = "patient", X = 100, Y = 420, Width = 500, Height = 160 };
var order = new DiagramNodeSymbol { Id = "o", ModelObjectId = "order", X = 1180, Y = 220, Width = 680, Height = 560 };
var edge = new DiagramEdgeSymbol
{
    Id = "link", ModelRelationId = "rel", SourceNodeSymbolId = patient.Id, TargetNodeSymbolId = order.Id,
    SourceAnchor = new(340, 580.1), TargetAnchor = new(1520, 219.9), Label = "IDX_PAY_ORDER_PID"
};
var diagram = new Diagram { Kind = DiagramKind.ConceptualEr, NodeSymbols = [patient, order], EdgeSymbols = [edge] };
var document = new ModelDocument
{
    Kind = ModelKind.Conceptual, Diagrams = [diagram],
    ConceptualEntities = [new() { Id = "patient" }, new() { Id = "order" }],
    ConceptualRelationships = [new() { Id = "rel", EntityOneId = "patient", EntityTwoId = "order" }]
};

// 患者从上方移到左边后，保存的上下锚点可能还因坐标取整略微超出边框。
var horizontal = Paths().Single();
Check(horizontal.SequenceEqual([(600d, 500d), (1180d, 500d)]), "左右排列应从相对边水平直连");
Check(edge.SourceAnchor is { X: 340, Y: 580.1 } && edge.TargetAnchor is { X: 1520, Y: 219.9 } &&
    edge.BendPoints.Count == 0, "自动走线不得修改模型");

// 贴顶的小实体应在共同高度内水平连接，不能连到大实体的中心高度。
patient.Y = order.Y;
edge.SourceAnchor = new(600, 300);
edge.TargetAnchor = new(1180, 470);
Check(Paths().Single().SequenceEqual([(600d, 300d), (1180d, 300d)]), "不同高度的实体应取重叠区中线");

// 同一对实体的反向关系也应独立可见。
diagram.EdgeSymbols.Add(new() { Id = "rev", ModelRelationId = "rel", SourceNodeSymbolId = "o", TargetNodeSymbolId = "p" });
var parallel = Paths();
Check(parallel.Length == 2 && parallel.All(p => p.Length == 2 && p[0].Y == p[1].Y) &&
    parallel[0][0].Y != parallel[1][0].Y, "双向连线应错开");
diagram.EdgeSymbols.RemoveAt(1);

patient.X = 1290;
patient.Y = -160;
edge.SourceAnchor = new(1530, 0);
edge.TargetAnchor = new(1528, 220);
var vertical = Paths().Single();
Check(vertical.Length == 2 && vertical[0].X == vertical[1].X && vertical[0].Y == 0 && vertical[1].Y == 220,
    "上下排列有少量偏移时仍应竖直连接");

patient.X = 100;
edge.SourceAnchor = edge.TargetAnchor = null;
var angled = Paths().Single();
Check(angled.Length == 3 && Orthogonal(angled), "斜对角实体之间只需一个直角");

edge.SourceAnchor = new(600, -80);
edge.TargetAnchor = new(1180, 300);
edge.BendPoints = [new(840, -80), new(840, 300)];
Check(Paths().Single().SequenceEqual([(600d, -80d), (840d, -80d), (840d, 300d), (1180d, 300d)]),
    "手工折点和端点应原样保留");
diagram.DisplayPreferences.LineRoutingStyle = "Direct";
var direct = Paths().Single();
Check(direct.Length == 2 && direct[0].X != direct[1].X && direct[0].Y != direct[1].Y && edge.BendPoints.Count == 2,
    "显式直线模式可斜连且不清除手工折点");

diagram.DisplayPreferences.LineRoutingStyle = "Orthogonal";
edge.BendPoints.Clear();
edge.TargetNodeSymbolId = patient.Id;
document.ConceptualRelationships[0].EntityTwoId = patient.ModelObjectId;
var loop = Paths().Single();
Check(loop.Length >= 4 && loop[0] != loop[^1] && loop.Any(p => p.X > 600), "只有旧端点的自引用也要绕到卡片外");

// 物理表可能因列数变高或受最小宽度约束。第一次插入折点时应固定屏幕上看到的两个端点。
var physical = new Diagram
{
    TableSymbols = [new() { Id = "a", Width = 200, Height = 120 }, new() { Id = "b", X = 500, Height = 320 }],
    ForeignKeySymbols = [new() { Id = "fk", SourceTableSymbolId = "a", TargetTableSymbolId = "b",
        SourceAnchor = new(100, 120), TargetAnchor = new(620, 0) }]
};
var session = new DocumentSession(new ModelDocument { Diagrams = [physical] });
session.UpdateForeignKeyBendPoints(physical.Id, "fk", [new(360, 60)]);
var edited = session.Document.Diagrams.Single().ForeignKeySymbols.Single();
Check(edited.SourceAnchor is { X: 200, Y: 60 } && edited.TargetAnchor is { X: 500, Y: 60 },
    "首次加点后两端应保持在自动路径的位置，且按原生表宽保存");
Check(session.Undo() && session.Document.Diagrams.Single().ForeignKeySymbols.Single() is
    { SourceAnchor: { X: 100, Y: 120 }, TargetAnchor: { X: 620, Y: 0 }, BendPoints.Count: 0 },
    "撤销首次加点应同时还原原生锚点");

// 从门诊结算图的横竖直线、单折和双折三种路径出发，实际执行图符移动和撤销。
edge.TargetNodeSymbolId = order.Id;
document.ConceptualRelationships[0].EntityTwoId = order.ModelObjectId;
patient.X = 260; patient.Y = 49; patient.Width = 787; patient.Height = 509;
order.X = 2308; order.Y = 1073; order.Width = 711; order.Height = 266;
edge.SourceAnchor = new(1047, 442);
edge.TargetAnchor = new(2687, 1073);
edge.BendPoints = [new(2687, 442)];
diagram.NodeSymbols.Add(new() { Id = "middle", X = 1338, Y = 105, Width = 748, Height = 323 });
var initial = Paths().Single();
Check(initial.Length == 3 && Orthogonal(initial), "无遮挡时应保留原生直角");
var moving = new DocumentSession(document);
moving.MoveTableSymbol(diagram.Id, "middle", 1338, 344);
var detour = Paths(moving.Document).Single();
Check(detour.Length == 4 && Orthogonal(detour) && detour[1].Y > 667 && detour[1].Y < 1073,
    "中间实体移到原连线上时应绕到两排之间");
Check(moving.Undo() && Paths(moving.Document).Single().SequenceEqual(initial), "撤销移动应恢复走线");

diagram.NodeSymbols.RemoveAt(2);
edge.BendPoints = [new(1100, 442), new(1100, 840), new(2687, 840)];
moving = new DocumentSession(document);
moving.MoveTableSymbol(diagram.Id, patient.Id, 300, 80);
moving.MoveTableSymbol(diagram.Id, order.Id, 2380, 1100);
var moved = Paths(moving.Document).Single();
Check(Orthogonal(moved) && moved[0] == (1087d, 442d) && moved[^1] == (2687d, 1100d),
    "移动后两端应自动对准最近的原生折点");
Check(moving.Document.Diagrams.Single().EdgeSymbols.Single().BendPoints.Select(p => (p.X, p.Y))
    .SequenceEqual(edge.BendPoints.Select(p => (p.X, p.Y))), "规整不能把临时转角写进手工折点列表");

List<int> indices = [];
var draft = ErRelationshipPath.Visible((0, 0, 200, 120), (600, 240, 200, 120), false, false,
    [new(280, 60), new(420, 300)], null, null, insertIndices: indices);
Check(Orthogonal(draft.Select(p => (p.X, p.Y)).ToArray()) && indices.SequenceEqual([0, 1, 1, 2]),
    "手工点间补出的临时直角两侧必须指向相同的插入下标");
var outside = ErRelationshipPath.Visible((0, 0, 200, 120), (600, 0, 200, 120), false, false,
    [new(400, 240)], new(200, 60), new(600, 60));
Check(outside[0].Y == 120 && outside[^1].Y == 120 && outside.All(p => p.Y is 120 or 240) &&
    outside.Zip(outside.Skip(1)).All(pair => pair.First.X <= pair.Second.X),
    "向下拖动中点后应从表底部绕行，避免沿同一竖线折返");
Console.WriteLine("ER relationship routing passed");

/// <summary>检查每一段只改变一个坐标，同时拒绝重合的连续顶点。</summary>
/// <param name="points">由路径投影或 SVG 读回的有序图纸坐标。</param>
/// <returns>至少包含一段且每一段都严格水平或垂直时为真。</returns>
static bool Orthogonal((double X, double Y)[] points) =>
    points.Length > 1 && points.Zip(points.Skip(1)).All(pair =>
        (pair.First.X == pair.Second.X) != (pair.First.Y == pair.Second.Y));

/// <summary>读取当前图纸实际导出的折线，用相同模型依次模拟图元移动及切换路由模式。</summary>
/// <param name="snapshot">可选的会话编辑快照，缺省使用样例文档。</param>
/// <returns>按图符顺序排列的 SVG 折线，每条从源端到目标端。</returns>
(double X, double Y)[][] Paths(ModelDocument? snapshot = null)
{
    var svg = XDocument.Parse(new DiagramSvgExporter().ExportDiagramToSvg(snapshot ?? document, diagram.Id));
    return svg.Descendants(XName.Get("polyline", "http://www.w3.org/2000/svg"))
        .Select(line => line.Attribute("points")!.Value.Split(' ').Select(point =>
        {
            var xy = point.Split(',');
            return (double.Parse(xy[0], CultureInfo.InvariantCulture), double.Parse(xy[1], CultureInfo.InvariantCulture));
        }).ToArray()).ToArray();
}

/// <summary>验证当前场景，遇到偏离预期的走线立即终止回归程序。</summary>
/// <param name="ok">实际线段是否满足布局约束。</param>
/// <param name="reason">标明失败的场景和预期效果。</param>
/// <exception cref="InvalidOperationException">可见路径或模型内容与预期不符。</exception>
static void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException(reason);
}
