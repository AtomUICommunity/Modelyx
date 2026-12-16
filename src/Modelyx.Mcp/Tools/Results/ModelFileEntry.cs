namespace Modelyx.Mcp.Tools.Results;

/// <summary>指定目录中的模型候选文件或可继续浏览的目录。</summary>
/// <param name="Path">可传给其他 MCP 工具的工作区相对路径。</param>
/// <param name="Kind">目录为 directory，模型候选文件为 model。</param>
internal sealed record ModelFileEntry(string Path, string Kind);
