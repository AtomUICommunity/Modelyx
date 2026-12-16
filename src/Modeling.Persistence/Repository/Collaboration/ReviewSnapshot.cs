namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>待审变更的服务器身份、基线和内容。</summary>
public sealed record ReviewSnapshot(Guid Id, string MemberId, string Author, SharedModelCommit Change);
