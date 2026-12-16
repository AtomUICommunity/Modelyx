namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>审批绑定待审内容的唯一标识，禁止审批未查看的替换版本。</summary>
public sealed record ReviewDecision(Guid Id, bool Approve);
