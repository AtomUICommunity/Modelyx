namespace Modeling.Workbench.Services;

/// <summary>一次目录选择授予的只读文件集合，仅在本次工程打开期间有效。</summary>
public interface ISelectedProjectDirectory : IDisposable
{
    /// <summary>文件的斜杠路径，第一段是所选目录名，用于匹配工程引用。</summary>
    IReadOnlyList<string> FilePaths { get; }

    /// <summary>读取目录选择结果中已登记的文件。</summary>
    /// <param name="relativePath">此前由宿主返回的文件路径，包含所选目录名。</param>
    /// <returns>用于工程解析的文本内容。</returns>
    Task<string> ReadTextAsync(string relativePath);
}
