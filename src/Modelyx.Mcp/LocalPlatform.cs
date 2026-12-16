using Modeling.Workbench.Services;

namespace Modelyx.Mcp;

/// <summary>独立模式不访问系统剪贴板、对话框或外部目录，文件操作由受限的 MCP 工具提供。</summary>
internal sealed class LocalPlatform : IWorkbenchPlatformService
{
    public Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(string title, IReadOnlyList<string> patterns)
        => throw new InvalidOperationException("请使用 workbench_open。");
    public Task<(string FileName, string? LocalPath)?> SaveTextFileAsync(string title, string suggestedFileName, string defaultExtension, string content)
        => throw new InvalidOperationException("请使用 workbench_save。");
    public Task<string?> SaveBinaryFileAsync(string title, string suggestedFileName, string defaultExtension, string mediaType, byte[] content)
        => throw new InvalidOperationException("请使用桌面端导出。");
    public Task<bool> CopyToClipboardAsync(string text) => Task.FromResult(false);
    public Task SetDarkModeAsync(bool isDarkMode) => Task.CompletedTask;
}
