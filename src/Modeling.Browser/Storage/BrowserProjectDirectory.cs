using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Modeling.Workbench.Services;

namespace Modeling.Browser.Storage;

/// <summary>由浏览器的原生目录选择器授予的临时 File 读取范围。</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserProjectDirectory : ISelectedProjectDirectory
{
    private readonly JSObject _directory;

    /// <summary>保存当前选择的 JavaScript 对象及其可用路径索引。</summary>
    /// <param name="directory">所选目录的 File 集合句柄。</param>
    private BrowserProjectDirectory(JSObject directory)
    {
        _directory = directory;
        FilePaths = JsonSerializer.Deserialize<string[]>(GetPaths(directory)) ?? [];
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> FilePaths { get; }

    /// <summary>在当前浏览器会话打开系统目录选择器。</summary>
    /// <returns>用户选中的读取范围，取消时返回空。</returns>
    internal static async Task<ISelectedProjectDirectory?> PickAsync()
    {
        var directory = await Pick();
        if (directory is null) return null;
        try { return new BrowserProjectDirectory(directory); }
        catch { directory.Dispose(); throw; }
    }

    /// <inheritdoc/>
    public async Task<string> ReadTextAsync(string relativePath)
    {
        try { return await ReadFile(_directory, relativePath); }
        catch (JSException ex) { throw new IOException("无法读取所选目录中的模型文件。", ex); }
    }

    /// <summary>释放指向本次目录文件集合的 JavaScript 句柄。</summary>
    public void Dispose() => _directory.Dispose();

    /// <summary>从浏览器获取目录内文件句柄，取消时返回空。</summary>
    [JSImport("pickProjectDirectory", "modeling.browser.storage")]
    [return: JSMarshalAs<JSType.Promise<JSType.Object>>]
    private static partial Task<JSObject?> Pick();

    /// <summary>读取文件路径索引，避免预读整个目录的文件内容。</summary>
    /// <param name="directory">浏览器选择结果。</param>
    /// <returns>包含所有相对路径的 JSON 字符串。</returns>
    [JSImport("getProjectDirectoryPaths", "modeling.browser.storage")]
    private static partial string GetPaths(JSObject directory);

    /// <summary>异步从已授权的 File 读取文本内容。</summary>
    /// <param name="directory">浏览器选择结果。</param>
    /// <param name="relativePath">已有文件句柄对应的相对路径。</param>
    /// <returns>解码后的模型原始文本。</returns>
    [JSImport("readProjectDirectoryFile", "modeling.browser.storage")]
    private static partial Task<string> ReadFile(JSObject directory, string relativePath);
}
