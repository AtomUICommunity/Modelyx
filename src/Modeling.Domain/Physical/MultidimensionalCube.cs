namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据模型中的多维星型/雪花模型立方体定义（PDM Multidimensional Cube），关联事实表、维度表与度量指标。
/// </summary>
public sealed class MultidimensionalCube
{
    /// <summary>
    /// 初始化多维立方体定义实例。
    /// </summary>
    public MultidimensionalCube()
    {
    }

    /// <summary>
    /// 获取或设置立方体全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置立方体显示名称（例如“销售分析立方体”）。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置立方体物理标识符（例如 <c>CUBE_SALES</c>）。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置关联的中心事实表稳定标识（Fact Table）。
    /// </summary>
    public string FactTableId { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置关联的维度表稳定标识集合（Dimension Tables）。
    /// </summary>
    public List<string> DimensionTableIds { get; set; } = [];

    /// <summary>
    /// 获取或设置度量指标表达式集合（例如 <c>SUM(TotalAmount)</c>、<c>COUNT(OrderId)</c>）。
    /// </summary>
    public List<string> Measures { get; set; } = [];

    /// <summary>
    /// 获取或设置立方体业务注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前多维立方体的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public MultidimensionalCube Clone()
    {
        return new MultidimensionalCube
        {
            Id = Id,
            Name = Name,
            Code = Code,
            FactTableId = FactTableId,
            DimensionTableIds = [.. DimensionTableIds],
            Measures = [.. Measures],
            Comment = Comment
        };
    }
}
