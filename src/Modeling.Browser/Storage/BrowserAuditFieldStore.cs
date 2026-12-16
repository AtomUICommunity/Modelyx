using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Modeling.Workbench.Services.AuditFields;

namespace Modeling.Browser.Storage;

/// <summary>通过 IndexedDB 异步读写字段库，刷新页面或重新打开同一站点可继续使用。</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserAuditFieldStore : IAuditFieldStore
{
    /// <inheritdoc />
    public Task<string?> ReadAsync() => ReadLibrary();

    /// <inheritdoc />
    public Task<bool> TryWriteAsync(string? expected, string content) => TryWriteLibrary(expected, content);

    /// <summary>读取当前站点保存的个人库，尚未建立时返回空值。</summary>
    [JSImport("readAuditLibrary", "modeling.browser.storage")]
    private static partial Task<string?> ReadLibrary();

    /// <summary>在同一个读写事务中核对旧值后保存，避免标签页间覆盖。</summary>
    [JSImport("tryWriteAuditLibrary", "modeling.browser.storage")]
    private static partial Task<bool> TryWriteLibrary(string? expected, string content);
}
