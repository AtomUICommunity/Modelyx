namespace Modeling.Domain.DataMovement;

/// <summary>
/// 表示数据移动模型（DMM / ETL）中的数据流节点（数据源、转换算子、聚合/关联或目标数仓）。
/// </summary>
public sealed class DmmNode
{
    /// <summary>初始化 DMM 节点实例。</summary>
    public DmmNode()
    {
    }

    /// <summary>获取或设置节点唯一标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置节点显示名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>源文件技术代码，独立于可更改的显示名称。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>的具体对象类名，如 DatabaseInput、DataUnion 或 TransformationStart。</summary>
    public string? NativeType { get; set; }

    /// <summary>所属包、转换过程、转换任务或控制流的稳定标识；顶层对象无所属对象。</summary>
    public string? ParentId { get; set; }

    /// <summary>该步骤的按原始顺序排列的输出结构列，包含来自其他步骤或外部表的来源映射。</summary>
    public List<DmmColumn> Columns { get; set; } = [];

    /// <summary>获取或设置节点类别（Source / Transform / Target）。</summary>
    public string NodeKind { get; set; } = "Transform";

    /// <summary>获取或设置转换规则或来源表说明。</summary>
    public string TransformationRule { get; set; } = string.Empty;

    /// <summary>创建当前 DMM 节点的深拷贝。</summary>
    /// <returns>独立副本。</returns>
    public DmmNode Clone()
    {
        return new DmmNode
        {
            Id = Id,
            Name = Name,
            Code = Code,
            NativeType = NativeType,
            ParentId = ParentId,
            Columns = Columns.Select(c => c.Clone()).ToList(),
            NodeKind = NodeKind,
            TransformationRule = TransformationRule
        };
    }
}
