using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.ViewModels;

/// <summary>更换边界事件图符的附着活动，同时保留其在原任务边缘上的边和相对位置。</summary>
internal static class BpmBoundaryAttachment
{
    internal static void Move(Diagram diagram, DiagramNodeSymbol shape, string? hostId)
    {
        var previous = diagram.NodeSymbols.FirstOrDefault(s => s.Id == shape.ParentSymbolId);
        if (previous != null && previous.ModelObjectId == hostId) return;
        double cx = shape.X + shape.Width / 2, cy = shape.Y + shape.Height / 2;
        var target = hostId == null ? null : diagram.NodeSymbols.Where(s => s.ModelObjectId == hostId)
            .MinBy(s => Math.Pow(cx - s.X - s.Width / 2, 2) + Math.Pow(cy - s.Y - s.Height / 2, 2));
        shape.ParentSymbolId = target?.Id;
        if (target == null) return;
        var origin = previous ?? target;
        double x = Math.Clamp((cx - origin.X) / Math.Max(origin.Width, 1), 0, 1);
        double y = Math.Clamp((cy - origin.Y) / Math.Max(origin.Height, 1), 0, 1);
        if (Math.Min(x, 1 - x) * origin.Width < Math.Min(y, 1 - y) * origin.Height) x = x < 0.5 ? 0 : 1;
        else y = y < 0.5 ? 0 : 1;
        shape.X = target.X + x * target.Width - shape.Width / 2;
        shape.Y = target.Y + y * target.Height - shape.Height / 2;
    }
}
