namespace Modelyx.Mcp.Tools.Results;

/// <summary>用于定位模型顶层对象的检索结果。</summary>
/// <param name="Collection">模型 JSON 中的顶层对象集合名。</param>
/// <param name="Id">集合中的对象稳定 ID。</param>
/// <param name="Name">对象显示名，未定义时为空。</param>
/// <param name="Code">对象的业务代码或约束名，未定义时为空。</param>
internal sealed record ModelObjectMatch(string Collection, string Id, string? Name, string? Code);
