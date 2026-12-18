namespace Modeling.Workbench.Canvas;

/// <summary>概念或逻辑实体的一个属性行，画布按图纸偏好分别呈现各字段。</summary>
/// <param name="Name">属性的业务名称。</param>
/// <param name="Code">属性的业务代码。</param>
/// <param name="DataType">含长度或精度、小数位的显示类型。</param>
/// <param name="IsPrimaryIdentifier">属性是否属于实体的主标识符。</param>
/// <param name="IsMandatory">属性是否必填，与主标识标记独立显示。</param>
public sealed record CanvasEntityAttributeRow(string Name, string Code, string DataType, bool IsPrimaryIdentifier, bool IsMandatory)
{
    /// <summary>概念属性绑定标识。共享数据项的各个绑定可分别排序。</summary>
    public string AttributeId { get; init; } = "";
}
