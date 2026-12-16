namespace Modeling.Domain.Diagrams;

/// <summary>原生 UML 时序图的交互外框或组合片段。</summary>
/// <param name="Title">交互名称，或组合片段运算符（如 opt、alt）。</param>
/// <param name="Condition">组合片段条件。交互外框为空。</param>
/// <param name="IsInteraction">是否为包围整张时序图的交互外框。</param>
/// <param name="X">图纸逻辑像素中的左坐标。</param>
/// <param name="Y">图纸逻辑像素中的上坐标。</param>
/// <param name="Width">图纸逻辑像素中的宽度。</param>
/// <param name="Height">图纸逻辑像素中的高度。</param>
public sealed record DiagramSequenceFrame(string Title, string? Condition, bool IsInteraction,
    double X, double Y, double Width, double Height);
