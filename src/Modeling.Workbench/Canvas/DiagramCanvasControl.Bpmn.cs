using Avalonia;
using Avalonia.Media;
using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.Canvas;

public sealed partial class DiagramCanvasControl
{
    private static bool IsBpmContainer(DiagramSymbolKind kind) => kind is DiagramSymbolKind.BpmParticipant or DiagramSymbolKind.BpmLaneGroup;

    /// <summary>参与者和泳道分组画在连线和活动后面，使用当前图纸中的符号尺寸。</summary>
    private static void DrawBpmContainer(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        var rect = ComputeShapeRect(node);
        var ink = new SolidColorBrush(node.IsSelected ? Color.Parse("#1677FF") : dark ? Color.Parse("#94A3B8") : Color.Parse("#64748B"));
        var pen = new Pen(ink, node.IsSelected ? 2 : 1);
        context.DrawRectangle(null, pen, rect);
        if (node.Kind != DiagramSymbolKind.BpmParticipant || node.Title.Length == 0) return;
        double band = Math.Min(30, rect.Width / 4);
        context.DrawLine(pen, new Point(rect.X + band, rect.Y), new Point(rect.X + band, rect.Bottom));
        var label = CreateText(node.Title, 12, FontWeight.SemiBold, ink, Math.Max(1, rect.Height - 5));
        var center = new Point(rect.X + band / 2, rect.Center.Y);
        using (context.PushTransform(Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(center.X, center.Y)))
            context.DrawText(label, new Point(-label.Width / 2, -label.Height / 2));
    }

    /// <summary>按 BPMN 类别绘制数据对象、边界事件、消息、会话和编排活动。</summary>
    private static void DrawBpmnNode(DrawingContext context, CanvasShapeNode node, bool dark)
    {
        var r = ComputeShapeRect(node);
        if (r.Width <= 0 || r.Height <= 0) return;
        var ink = new SolidColorBrush(node.IsSelected ? Color.Parse("#1677FF") : dark ? Color.Parse("#CCD5E1") : Color.Parse("#354757"));
        var fill = new SolidColorBrush(dark ? Color.Parse("#253544") : Color.Parse("#F8FBFD"));
        var pen = new Pen(ink, node.IsSelected ? 2.4 : 1.5);
        double fold = Math.Min(r.Width, r.Height) / 4;
        Point At(double x, double y) => new(r.X + x * r.Width, r.Y + y * r.Height);
        void Outline(params Point[] corners)
        {
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(corners[0], true);
                foreach (var point in corners.Skip(1)) path.LineTo(point);
                path.EndFigure(true);
            }
            context.DrawGeometry(fill, pen, geometry);
        }
        bool labelBelow = true;
        switch (node.Kind)
        {
            case DiagramSymbolKind.BpmMessageFormat:
                context.DrawRectangle(fill, pen, r);
                context.DrawLine(pen, r.TopLeft, At(.5, .57));
                context.DrawLine(pen, At(.5, .57), r.TopRight);
                break;
            case DiagramSymbolKind.BpmVariable:
            case DiagramSymbolKind.BpmFileObject:
                var corner = new Point(r.Right - fold, r.Top);
                var side = new Point(r.Right, r.Top + fold);
                Outline(r.TopLeft, corner, side, r.BottomRight, r.BottomLeft);
                context.DrawLine(pen, corner, new Point(corner.X, side.Y));
                context.DrawLine(pen, new Point(corner.X, side.Y), side);
                if (node.Kind == DiagramSymbolKind.BpmFileObject)
                {
                    context.DrawLine(pen, At(.20, .49), At(.76, .49));
                    context.DrawLine(pen, At(.20, .67), At(.62, .67));
                }
                break;
            case DiagramSymbolKind.BpmExtendedObject:
                context.DrawRectangle(fill, pen, r);
                var caption = string.IsNullOrWhiteSpace(node.Stereotype) ? node.Title : $"«{node.Stereotype}»\n{node.Title}";
                var text = CreateText(caption, 11, FontWeight.Normal, ink, Math.Max(1, r.Width - 5));
                context.DrawText(text, new Point(r.Center.X - text.Width / 2, r.Center.Y - text.Height / 2));
                return;
            case DiagramSymbolKind.BpmBoundaryEvent:
                double radius = Math.Min(r.Width, r.Height) / 2;
                context.DrawEllipse(fill, pen, r.Center, radius, radius);
                context.DrawEllipse(null, pen, r.Center, radius * .82, radius * .82);
                if (node.Stereotype.Contains("Timer", StringComparison.OrdinalIgnoreCase))
                {
                    context.DrawLine(pen, r.Center, new Point(r.Center.X, r.Center.Y - radius * .5));
                    context.DrawLine(pen, r.Center, new Point(r.Center.X + radius * .4, r.Center.Y));
                }
                break;
            case DiagramSymbolKind.BpmConversationNode:
                Outline(At(.20, 0), At(.80, 0), At(1, .5), At(.80, 1), At(.20, 1), At(0, .5));
                break;
            default:
                labelBelow = false;
                context.DrawRectangle(fill, pen, r, 6, 6);
                if (node.Kind == DiagramSymbolKind.BpmChoreographyTask)
                {
                    context.DrawLine(pen, At(0, .23), At(1, .23));
                    context.DrawLine(pen, At(0, .77), At(1, .77));
                }
                else context.DrawText(CreateText("↗", 12, FontWeight.Bold, ink, 18), At(.03, .01));
                break;
        }
        var label = CreateText(node.Title, 11, FontWeight.Normal, ink, Math.Max(node.Kind == DiagramSymbolKind.BpmFileObject ? 160 : labelBelow ? 60 : 1, r.Width - 5));
        context.DrawText(label, new Point(r.Center.X - label.Width / 2, labelBelow ? r.Bottom + 2 : r.Center.Y - label.Height / 2));
    }
}
