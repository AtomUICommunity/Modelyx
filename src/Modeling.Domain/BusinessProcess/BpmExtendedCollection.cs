namespace Modeling.Domain.BusinessProcess;

/// <summary>扩展模型定义的命名集合；成员是当前文档对象的稳定标识，如数据抽取模型中的 ActiveConnection。</summary>
public sealed record BpmExtendedCollection(string Id, string Name, string CollectionName, string? OwnerId, List<string> MemberIds);
