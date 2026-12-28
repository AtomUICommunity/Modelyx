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

// 过敏信息到人员的原生线在人员影像下方拐弯，文件还可能保留共线点。仅移动第三张表也应立即重算。
patient.X = 132; patient.Y = 498; patient.Width = 656; patient.Height = 242;
order.X = 1258; order.Y = -100; order.Width = 500; order.Height = 446;
edge.SourceAnchor = new(460, 498);
edge.TargetAnchor = new(1258, 260);
edge.BendPoints = [new(460, 260), new(820, 260)];
diagram.NodeSymbols.Add(new() { Id = "image", X = 348, Y = 60, Width = 480, Height = 137 });
var original = Paths().Single();
moving = new DocumentSession(document);
moving.MoveTableSymbol(diagram.Id, "image", 348, 249);
var exposed = Paths(moving.Document).Single();
Check(Clear(exposed, (348, 249, 480, 137)) && exposed[0].Y == 498 && exposed[^1].Y == 346,
    "人员影像遮住原生折点时应改走两表之间的空隙");
Check(moving.Document.Diagrams.Single().EdgeSymbols.Single().BendPoints.Select(p => (p.X, p.Y))
    .SequenceEqual([(460d, 260d), (820d, 260d)]), "临时绕行不能覆盖保存的原生折点");
Check(moving.Undo() && Paths(moving.Document).Single().SequenceEqual(original), "撤销遮挡后恢复原生折点");

// 水平、垂直排列时，必须能够沿同侧边绕到整排表的外部。反向和平行线也不能合并为一条。
var a = (0d, 0d, 240d, 120d);
var b = (800d, 0d, 240d, 120d);
var block = (340d, -60d, 300d, 240d);
var row = ErRelationshipPath.Visible(a, b, false, false, [], null, null, entities: [a, block, b]);
Check(row.Count == 4 && Clear(Points(row), a, block, b), "水平三表应从上方或下方绕行");
var reverse = ErRelationshipPath.Visible(b, a, false, false, [], null, null, (1, 2), entities: [a, block, b]);
Check(Clear(Points(reverse), a, block, b) && !Points(reverse).Reverse().SequenceEqual(Points(row)),
    "反向平行线绕行后仍应错开");
var below = (0d, 620d, 240d, 120d);
var horizontalBlock = (-80d, 230d, 420d, 240d);
var column = ErRelationshipPath.Visible(a, below, false, false, [], null, null, entities: [a, below, horizontalBlock]);
Check(column.Count == 4 && Clear(Points(column), a, below, horizontalBlock), "垂直三表应从左侧或右侧绕行");
var upper = (300d, -500d, 160d, 580d);
var lower = (560d, 40d, 150d, 620d);
var maze = ErRelationshipPath.Visible(a, b, false, false, [], null, null, entities: [a, upper, lower, b]);
Check(Clear(Points(maze), a, upper, lower, b) && maze.All(p => p.Y > -500 && p.Y < 660),
    "交错的障碍之间应穿过可用通道，避免大幅绕远或折返穿过端点表");
indices.Clear();
var hidden = ErRelationshipPath.Visible(a, b, false, false, [new(480, 60), new(480, 60)], null, null,
    insertIndices: indices, entities: [a, block, b]);
Check(Clear(Points(hidden), a, block, b) && indices.Count == hidden.Count - 1 && indices.All(i => i is >= 0 and <= 2),
    "被遮住的重复折点不能造成编辑下标与可见线段数不符");
var returning = ErRelationshipPath.Visible(a, b, false, false,
    [new(300, 60), new(300, 90), new(-40, 90), new(-40, -50), new(620, -50), new(620, 60)],
    null, null, entities: [a, b]);
Check(Clear(Points(returning), a, b), "端点表移到原生折线中间时也不能被穿过");
var straight = ErRelationshipPath.Visible(a, b, false, true, [], null, null, entities: [a, block, b]);
Check(straight.Count == 2, "显式直线模式仍然直连");
var beside = (248d, 0d, 200d, 120d);
var self = ErRelationshipPath.Visible(a, a, true, false, [], null, null, entities: [a, beside]);
Check(self.Count == 4 && Clear(Points(self), a, beside), "只有两张表时自引用也要避让邻表");

// 从真实物理模型导出并首次添加折点，验证物理表显示高度、前景便签和端点固定都使用相同的路径。
var pdm = new Diagram
{
    Kind = DiagramKind.PhysicalEr,
    TableSymbols = [new() { Id = "sa", TableId = "ta", Height = 120 },
        new() { Id = "sb", TableId = "tb", X = 800, Height = 120 },
        new() { Id = "sc", TableId = "tc", X = 340, Y = -60, Width = 300, Height = 60 }],
    ForeignKeySymbols = [new() { Id = "ab", ForeignKeyId = "fk", SourceTableSymbolId = "sa", TargetTableSymbolId = "sb" }]
};
var pdmDocument = new ModelDocument
{
    Diagrams = [pdm],
    Tables = [new() { Id = "ta" }, new() { Id = "tb" }, new() { Id = "tc", Columns = [new(), new(), new(), new(), new(), new()] }],
    ForeignKeys = [new() { Id = "fk", ChildTableId = "ta", ParentTableId = "tb" }]
};
var fkPath = Paths(pdmDocument).Single();
Check(Clear(fkPath, a, b, (340, -60, 300, 196)), "物理表因列数撑高时外键应避开实际显示区域");
var editing = new DocumentSession(pdmDocument);
editing.UpdateForeignKeyBendPoints(pdm.Id, "ab", fkPath[1..^1].Select(p => new DiagramPoint(p.X, p.Y)).ToList());
var pinned = editing.Document.Diagrams.Single().ForeignKeySymbols.Single();
Check((pinned.SourceAnchor!.X, pinned.SourceAnchor.Y) == fkPath[0] &&
    (pinned.TargetAnchor!.X, pinned.TargetAnchor.Y) == fkPath[^1], "首次插入折点时固定绕行后的实际端点");
pdm.TableSymbols.RemoveAt(2);
pdm.Annotations.Add(new() { X = 340, Y = -60, Width = 300, Height = 240, Kind = DiagramAnnotationKind.Note });
Check(Clear(Paths(pdmDocument).Single(), block), "前景便签也应避让");
pdm.Annotations[0].Kind = DiagramAnnotationKind.ArchitectureArea;
Check(Paths(pdmDocument).Single().Length == 2, "背景分区不应触发绕行");
var svgWithArea = new DiagramSvgExporter().ExportDiagramToSvg(pdmDocument, pdm.Id);
int background = svgWithArea.IndexOf("<rect x=\"340\"", StringComparison.Ordinal);
Check(background >= 0 && background < svgWithArea.IndexOf("<polyline ", StringComparison.Ordinal),
    "导出的分区底色应在连线之前绘制");
pdm.Annotations[0].Kind = DiagramAnnotationKind.Rectangle;
pdm.Annotations[0].FillColor = "Transparent";
Check(Paths(pdmDocument).Single().Length == 2, "透明边框不应触发绕行");
pdm.Annotations[0].FillColor = "#FFFBE6";
Check(Clear(Paths(pdmDocument).Single(), block), "前景实心矩形应参与避让");

// 概念及逻辑 ER 继承主线与子分支同样走自动正交规整与避障，小尺寸 ISA 枢纽拖动和绕障都保持正交。
var role = new DiagramNodeSymbol { Id = "role", ModelObjectId = "e_role", Kind = DiagramSymbolKind.ConceptualEntity, X = 120, Y = 60, Width = 540, Height = 120 };
var hub = new DiagramNodeSymbol { Id = "hub", ModelObjectId = "inh_1", Kind = DiagramSymbolKind.InheritanceHub, X = 520, Y = 240, Width = 44, Height = 28 };
var child = new DiagramNodeSymbol { Id = "child", ModelObjectId = "e_child", Kind = DiagramSymbolKind.ConceptualEntity, X = 100, Y = 400, Width = 560, Height = 180 };
var inhRoot = new DiagramEdgeSymbol
{
    Id = "inh_root", ModelRelationId = "inh_1", SourceNodeSymbolId = hub.Id, TargetNodeSymbolId = role.Id,
    StyleKind = "Inheritance", SourceAnchor = new(542, 240), TargetAnchor = new(350, 180)
};
var inhBranch = new DiagramEdgeSymbol
{
    Id = "inh_branch", ModelRelationId = "inh_1", SourceNodeSymbolId = child.Id, TargetNodeSymbolId = hub.Id,
    StyleKind = "InheritanceLink", SourceAnchor = new(360, 400), TargetAnchor = new(542, 268),
    BendPoints = [new(400, 290)]
};
var cdmInheritanceDiagram = new Diagram
{
    Kind = DiagramKind.ConceptualEr,
    NodeSymbols = [role, hub, child],
    EdgeSymbols = [inhRoot, inhBranch]
};
var cdmInheritanceDoc = new ModelDocument
{
    Kind = ModelKind.Conceptual,
    Diagrams = [cdmInheritanceDiagram],
    ConceptualEntities = [new() { Id = "e_role" }, new() { Id = "e_child" }],
    ConceptualInheritances = [new() { Id = "inh_1", ParentEntityId = "e_role", ChildEntityIds = ["e_child"] }]
};
var inhPaths = Paths(cdmInheritanceDoc);
Check(inhPaths.Length == 2 && inhPaths[0].SequenceEqual([(542d, 240d), (542d, 180d)]),
    "无折点的 CDM 继承主线应按实时位置竖直规整");
Check(Orthogonal(inhPaths[1]) && inhPaths[1][0] == (400d, 400d) && inhPaths[1][^1] == (542d, 268d),
    "带原生折点的 CDM 继承分支应自动补角保持正交");

var inhSession = new DocumentSession(cdmInheritanceDoc);
inhSession.MoveTableSymbol(cdmInheritanceDiagram.Id, hub.Id, 240, 220);
var movedInh = Paths(inhSession.Document);
Check(movedInh[0].SequenceEqual([(262d, 220d), (262d, 180d)]), "向左拖动 ISA 后继承主线应继续竖直规整");
Check(Orthogonal(movedInh[1]) && movedInh[1][^1] == (262d, 248d), "向左拖动 ISA 后继承分支应继续保持正交");
Check(inhSession.Document.Diagrams.Single().EdgeSymbols[1].BendPoints.Select(p => (p.X, p.Y)).SequenceEqual([(400d, 290d)]),
    "继承线规整不得向原生折点列表写入临时转角");

// 在小尺寸 ISA 与子实体之间放置障碍实体时，继承分支应绕开障碍并保持严格正交。
var obstacle = new DiagramNodeSymbol { Id = "obs", ModelObjectId = "e_obs", Kind = DiagramSymbolKind.ConceptualEntity, X = 210, Y = 276, Width = 240, Height = 84 };
cdmInheritanceDoc.ConceptualEntities.Add(new() { Id = "e_obs" });
cdmInheritanceDiagram.NodeSymbols.Add(obstacle);
var avoidedInh = Paths(cdmInheritanceDoc);
Check(Clear(avoidedInh[1], (100, 400, 560, 180), (210, 276, 240, 84), (520, 240, 44, 28)),
    "继承分支遇到前景实体遮挡时应自动正交避障");

// LDM 继承线与直线模式同样遵循统一 ER 路由配置。
cdmInheritanceDiagram.Kind = DiagramKind.LogicalEr;
cdmInheritanceDiagram.NodeSymbols.Remove(obstacle);
inhBranch.BendPoints.Clear();
var ldmInh = Paths(cdmInheritanceDoc);
Check(ldmInh.All(Orthogonal) && ldmInh[1].SequenceEqual([(542d, 400d), (542d, 268d)]),
    "LDM 继承线无折点时也应竖直正交规整");
cdmInheritanceDiagram.DisplayPreferences.LineRoutingStyle = "Direct";
inhBranch.BendPoints = [new(400, 290)];
var directInh = Paths(cdmInheritanceDoc);
Check(directInh.All(p => p.Length == 2), "切换为直线模式时继承线应直连");

Console.WriteLine("ER relationship routing passed");

/// <summary>将领域路径转换为与 SVG 读回点相同的坐标表达。</summary>
/// <param name="path">领域路由生成的有序顶点。</param>
/// <returns>可直接比较横纵坐标的点序列。</returns>
static (double X, double Y)[] Points(List<DiagramPoint> path) => path.Select(p => (p.X, p.Y)).ToArray();

/// <summary>独立按水平和垂直线段核查开区间，允许起终点与两端图符边界相接。</summary>
/// <param name="path">待检查的画布或导出路径。</param>
/// <param name="boxes">不允许进入内部的矩形。</param>
/// <returns>无斜线、零长段及穿框线段时为真。</returns>
static bool Clear((double X, double Y)[] path, params (double X, double Y, double W, double H)[] boxes) =>
    Orthogonal(path) && path.Zip(path.Skip(1)).All(segment => boxes.All(rect =>
    {
        var (p, q) = segment;
        return p.X == q.X
            ? p.X <= rect.X || p.X >= rect.X + rect.W || Math.Max(p.Y, q.Y) <= rect.Y || Math.Min(p.Y, q.Y) >= rect.Y + rect.H
            : p.Y <= rect.Y || p.Y >= rect.Y + rect.H || Math.Max(p.X, q.X) <= rect.X || Math.Min(p.X, q.X) >= rect.X + rect.W;
    }));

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
    var model = snapshot ?? document;
    var svg = XDocument.Parse(new DiagramSvgExporter().ExportDiagramToSvg(model, model.Diagrams.Single().Id));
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
