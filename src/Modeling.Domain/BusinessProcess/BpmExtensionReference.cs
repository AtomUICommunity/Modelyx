namespace Modeling.Domain.BusinessProcess;

/// <summary>流程模型引用的 XEM 定义和原生目标资源；保留路径与标识以便 重新载入构造型。</summary>
public sealed record BpmExtensionReference(string Id, string Name, string Code, string TargetId,
    string TargetClassId, string? ResourceId, string? ResourceUrl, string? GenerationType, string? TargetStereotype);
