namespace Modelyx.Mcp.Tools.Results;

/// <summary>模型对象详情及所属集合。</summary>
/// <param name="Collection">模型 JSON 中的顶层对象集合名。</param>
/// <param name="Object">对应类别的领域对象，包含已建模的从属结构。</param>
internal sealed record ModelObjectDetails(string Collection, object Object);
