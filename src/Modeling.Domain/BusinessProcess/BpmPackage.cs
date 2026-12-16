namespace Modeling.Domain.BusinessProcess;

/// <summary>业务流程模型中的分层包。</summary>
/// <param name="Id">稳定对象标识。</param>
/// <param name="Name">显示名。</param>
/// <param name="Code">源文件模型编码。</param>
/// <param name="ParentId">直接父包，根包为空。</param>
public sealed record BpmPackage(string Id, string Name, string Code, string? ParentId);
