namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示图纸画布坐标系中的二维点位（单位：逻辑像素）。
/// </summary>
public sealed class DiagramPoint
{
    /// <summary>
    /// 初始化坐标为原点的二维点位。
    /// </summary>
    public DiagramPoint()
    {
    }

    /// <summary>
    /// 使用指定横纵坐标初始化二维点位。
    /// </summary>
    /// <param name="x">水平坐标（逻辑像素）。</param>
    /// <param name="y">垂直坐标（逻辑像素）。</param>
    public DiagramPoint(double x, double y)
    {
        X = x;
        Y = y;
    }

    /// <summary>
    /// 获取或设置水平 X 坐标（单位：逻辑像素）。
    /// </summary>
    public double X { get; set; }

    /// <summary>
    /// 获取或设置垂直 Y 坐标（单位：逻辑像素）。
    /// </summary>
    public double Y { get; set; }

    /// <summary>
    /// 创建当前点位的深拷贝副本。
    /// </summary>
    /// <returns>坐标相同的独立副本。</returns>
    public DiagramPoint Clone()
    {
        return new DiagramPoint(X, Y);
    }
}
