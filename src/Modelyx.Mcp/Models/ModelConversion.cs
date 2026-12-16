namespace Modelyx.Mcp.Models;

/// <summary>指定另存模型时执行的工作台正向转换。</summary>
internal enum ModelConversion
{
    /// <summary>保留原模型类别和内容，统一写出为 Modelyx JSON。</summary>
    Normalize,

    /// <summary>从概念实体、关系和继承生成逻辑模型。</summary>
    ConceptualToLogical,

    /// <summary>从逻辑实体和关系生成物理模型。</summary>
    LogicalToPhysical,

    /// <summary>从物理表和外键生成 UML 类及关系。</summary>
    PhysicalToOom
}
