namespace Modeling.Domain.Diagrams;

/// <summary>
/// 表示外键关系在图纸上的连线符号，可绑定具体源/目标表符号并保存手工调整的折线转折点。
/// </summary>
public sealed class ForeignKeySymbol
{
    /// <summary>
    /// 初始化外键连线符号实例。
    /// </summary>
    public ForeignKeySymbol()
    {
    }

    /// <summary>
    /// 获取或设置连线符号自身的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置所绑定的领域外键对象稳定标识。
    /// </summary>
    public string ForeignKeyId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置连线起点（子表端）绑定的表图形符号稳定标识。
    /// </summary>
    public string SourceTableSymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置连线终点（父表端）绑定的表图形符号稳定标识。
    /// </summary>
    public string TargetTableSymbolId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置有序连线中间转折点列表；为空时由画布自动路由正交折线。
    /// </summary>
    public List<DiagramPoint> BendPoints { get; set; } = [];

    /// <summary>
    /// 获取或设置连线在子表符号上的精确连接锚点坐标（保留源文件 端点布局；为空时由画布自动计算）。
    /// </summary>
    public DiagramPoint? SourceAnchor { get; set; }

    /// <summary>
    /// 获取或设置连线在父表符号上的精确连接锚点坐标（保留源文件 端点布局；为空时由画布自动计算）。
    /// </summary>
    public DiagramPoint? TargetAnchor { get; set; }

    /// <summary>
    /// 获取或设置是否在连线中点显示外键约束名标签。
    /// </summary>
    public bool ShowLabel { get; set; } = true;

    /// <summary>
    /// 创建当前外键连线符号的深拷贝副本。
    /// </summary>
    /// <returns>包含独立转折点列表的连线符号副本。</returns>
    public ForeignKeySymbol Clone()
    {
        return new ForeignKeySymbol
        {
            Id = Id,
            ForeignKeyId = ForeignKeyId,
            SourceTableSymbolId = SourceTableSymbolId,
            TargetTableSymbolId = TargetTableSymbolId,
            BendPoints = BendPoints.Select(point => point.Clone()).ToList(),
            SourceAnchor = SourceAnchor?.Clone(),
            TargetAnchor = TargetAnchor?.Clone(),
            ShowLabel = ShowLabel
        };
    }
}
