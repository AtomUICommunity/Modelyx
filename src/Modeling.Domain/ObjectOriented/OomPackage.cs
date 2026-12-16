namespace Modeling.Domain.ObjectOriented;

/// <summary>UML 模型包，父包为空表示直属模型。图符与对象所有权均引用其稳定标识。</summary>
public sealed record OomPackage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? ParentId { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
}
