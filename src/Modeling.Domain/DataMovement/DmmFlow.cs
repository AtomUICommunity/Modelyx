namespace Modeling.Domain.DataMovement;

/// <summary>
/// 表示数据移动模型（DMM / ETL）中节点之间的数据流管道连线。
/// </summary>
public sealed class DmmFlow
{
    /// <summary>初始化 DMM 数据流连线实例。</summary>
    public DmmFlow()
    {
    }

    /// <summary>获取或设置数据流唯一标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置源节点标识。</summary>
    public string SourceNodeId { get; set; } = string.Empty;

    /// <summary>获取或设置目标节点标识。</summary>
    public string TargetNodeId { get; set; } = string.Empty;

    /// <summary>获取或设置数据流映射说明。</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>源文件关系的技术代码；未命名的控制流可为空。</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>原生关系类型，分别为数据连接、任务内数据流、任务间控制流。</summary>
    public string? NativeType { get; set; }

    /// <summary>所属转换任务或控制流的标识，模型级数据连接可为空。</summary>
    public string? ParentId { get; set; }

    /// <summary>物理数据连接的访问标记（例如 RO、WO）；与图上连线端点方向独立。</summary>
    public string? AccessType { get; set; }

    /// <summary>创建当前数据流的深拷贝。</summary>
    /// <returns>独立副本。</returns>
    public DmmFlow Clone()
    {
        return new DmmFlow
        {
            Id = Id,
            SourceNodeId = SourceNodeId,
            TargetNodeId = TargetNodeId,
            Code = Code,
            NativeType = NativeType,
            ParentId = ParentId,
            AccessType = AccessType,
            Label = Label
        };
    }
}
