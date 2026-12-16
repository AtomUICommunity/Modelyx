namespace Modeling.Persistence.Repository.Collaboration;

/// <summary>按明确版本取回，以当前基线恢复为新提交。</summary>
public sealed record RevisionRequest(string Version, int BaseVersion);
