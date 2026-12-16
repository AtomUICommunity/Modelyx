namespace Modeling.Workbench.Services.AuditFields;

/// <summary>供无平台宿主的独立工作台与测试使用的会话存储。</summary>
internal sealed class MemoryAuditFieldStore : IAuditFieldStore
{
    private string? _content;
    private readonly object _gate = new();

    /// <inheritdoc />
    public Task<string?> ReadAsync()
    {
        lock (_gate) return Task.FromResult(_content);
    }

    /// <inheritdoc />
    public Task<bool> TryWriteAsync(string? expected, string content)
    {
        lock (_gate)
        {
            if (_content != expected) return Task.FromResult(false);
            _content = content;
            return Task.FromResult(true);
        }
    }
}
