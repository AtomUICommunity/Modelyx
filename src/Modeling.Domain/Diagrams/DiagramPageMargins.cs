namespace Modeling.Domain.Diagrams;

/// <summary>表示图纸四周的打印页边距。</summary>
/// <param name="Left">左侧边距，单位为千分之一英寸。</param>
/// <param name="Top">上方边距，单位为千分之一英寸。</param>
/// <param name="Right">右侧边距，单位为千分之一英寸。</param>
/// <param name="Bottom">下方边距，单位为千分之一英寸。</param>
public sealed record DiagramPageMargins(int Left, int Top, int Right, int Bottom);
