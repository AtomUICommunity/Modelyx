namespace Modeling.Domain.Requirements;

/// <summary>需求或模型指向另一需求、文件或外部设计对象的一条独立追溯关系。</summary>
public sealed class RequirementTraceLink
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string SourceId { get; set; } = "";
    public string TargetId { get; set; } = "";
    public string TargetName { get; set; } = "";
    public string TargetKind { get; set; } = "";
    public string LinkType { get; set; } = "";
    public RequirementTraceLink Clone() => (RequirementTraceLink)MemberwiseClone();
}
