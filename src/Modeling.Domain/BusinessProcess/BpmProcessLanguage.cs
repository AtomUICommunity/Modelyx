namespace Modeling.Domain.BusinessProcess;

/// <summary>源文件流程语言 XPL 的快捷方式和资源路径。</summary>
public sealed record BpmProcessLanguage(string Name, string Code, string TargetId, string TargetClassId, string? ResourceUrl);
