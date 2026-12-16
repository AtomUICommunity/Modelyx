using System.Xml.Linq;
using Modeling.Domain.Diagrams;

namespace Modeling.ModelXml.Parsing;

internal sealed partial class BehaviorModelXmlReader
{
    /// <summary>从当前时序图读出交互外框和组合片段，保留原图中的运算符和条件。</summary>
    /// <param name="symbol">当前图纸上正在读取的原生图符。</param>
    /// <param name="objectId">图符引用的原生定义 ID。</param>
    /// <param name="diagram">接收时序图框的领域图纸。</param>
    /// <param name="rect">图符转换后的图纸坐标范围。</param>
    /// <returns>属于已处理的时序图框时返回真。</returns>
    private bool ReadSequenceFrame(XElement symbol, string? objectId, Diagram diagram,
        (double X, double Y, double Width, double Height) rect)
    {
        bool outer = symbol.Name == O + "InteractionSymbol";
        if (!outer && symbol.Name != O + "InteractionFragmentSymbol") return false;
        var fragment = objectId is null ? null : _definitions.GetValueOrDefault(objectId);
        if (!outer && fragment is null) return false;

        string title = outer ? diagram.Name : A(fragment!, "FragmentType") ?? "fragment";
        string? condition = outer ? null : A(fragment!, "InteractionFragment.Condition");
        diagram.SequenceFrames.Add(new DiagramSequenceFrame(title, condition, outer, rect.X, rect.Y, rect.Width, rect.Height));
        return true;
    }

    /// <summary>依据内嵌生命线图符的点列确定实际纵向终点，避免将对象头的高度误用作整条生命线。</summary>
    /// <param name="symbol">包含从属生命线的原生时序对象图符。</param>
    /// <param name="top">对象头顶部的图纸坐标。</param>
    /// <param name="headHeight">对象头在图纸中的高度。</param>
    /// <returns>生命线终点相对头部顶部的距离。没有有效生命线图符时为空。</returns>
    private static double? ReadLifelineEndOffset(XElement symbol, double top, double headHeight)
    {
        var lifeline = symbol.Element(C + "SlaveSubSymbols")?.Element(O + "LifelineSymbol");
        if (lifeline is null) return null;
        var points = Points(A(lifeline, "ListOfPoints"));
        if (points.Count < 2) points = Points(A(lifeline, "Rect"));
        return points.Count < 2 ? null : Math.Max(headHeight, points.Max(point => point.Y) - top);
    }
}
