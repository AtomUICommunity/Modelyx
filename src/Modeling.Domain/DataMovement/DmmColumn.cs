namespace Modeling.Domain.DataMovement;

/// <summary>转换步骤的数据结构列，包括数据类型、表达式与源或目标字段引用。</summary>
public sealed class DmmColumn
{
    /// <summary>供列映射或排序引用的稳定列标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>列显示名称。</summary>
    public string Name { get; set; } = "";
    /// <summary>列技术代码，与显示名称分开保存。</summary>
    public string Code { get; set; } = "";
    /// <summary>源文件 DMM 数据类型代码。</summary>
    public string? DataType { get; set; }
    /// <summary>源文件列长度，为空表示原件未指定。</summary>
    public string? Length { get; set; }
    /// <summary>是否为必填列。</summary>
    public bool IsMandatory { get; set; }
    /// <summary>填充该列的原始表达式，允许跨多行。</summary>
    public string? SourceExpression { get; set; }
    /// <summary>来源列或外部快捷方式的稳定对象标识。</summary>
    public List<string> SourceObjectIds { get; set; } = [];
    /// <summary>输出目标列或外部快捷方式的稳定对象标识。</summary>
    public List<string> TargetObjectIds { get; set; } = [];

    /// <summary>复制实体和两个独立引用列表，以支持撤销与重做。</summary>
    public DmmColumn Clone()
    {
        var copy = (DmmColumn)MemberwiseClone();
        copy.SourceObjectIds = [.. SourceObjectIds];
        copy.TargetObjectIds = [.. TargetObjectIds];
        return copy;
    }
}
