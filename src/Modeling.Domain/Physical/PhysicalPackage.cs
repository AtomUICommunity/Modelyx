namespace Modeling.Domain.Physical;

/// <summary>物理模型中的原生包。名称与代码均可独立于父包修改，归属按稳定标识记录。</summary>
/// <param name="Id">原生 ObjectID 或工作台新建的标识。</param>
/// <param name="ParentId">父包标识，顶层包为空。</param>
/// <param name="Name">包的显示名称。</param>
/// <param name="Code">中的包代码。</param>
public sealed record PhysicalPackage(string Id, string? ParentId, string Name, string Code);
