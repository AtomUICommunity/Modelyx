using Modeling.Domain.Diagrams;

namespace Modeling.Workbench.Canvas;

/// <summary>
/// 表示用户在画布上拖拽或删减外键连线转折点后提交的路径更新请求参数。
/// </summary>
public sealed class CanvasBendPointRequest
{
    /// <summary>初始化连线转折点更新请求。</summary>
    /// <param name="fkSymbolId">外键连线符号或外键稳定标识。</param>
    /// <param name="bendPoints">更新后的转折点坐标序列。</param>
    public CanvasBendPointRequest(string fkSymbolId, IReadOnlyList<DiagramPoint> bendPoints)
    {
        FkSymbolId = fkSymbolId;
        BendPoints = bendPoints;
    }

    /// <summary>获取外键连线符号或外键稳定标识。</summary>
    public string FkSymbolId { get; }

    /// <summary>获取更新后的中间转折点列表。</summary>
    public IReadOnlyList<DiagramPoint> BendPoints { get; }
}
