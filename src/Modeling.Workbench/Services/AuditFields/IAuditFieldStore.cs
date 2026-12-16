namespace Modeling.Workbench.Services.AuditFields;

/// <summary>宿主负责持久保存当前用户的审计字段定义，内容独立于模型文件。</summary>
public interface IAuditFieldStore
{
    /// <summary>读取上次成功保存的 JSON，首次使用时返回空引用。</summary>
    Task<string?> ReadAsync();

    /// <summary>仅当存储仍与打开草稿时相同时替换内容，避免另一个窗口的修改被覆盖。</summary>
    /// <param name="expected">打开字段库时读到的 JSON。</param>
    /// <param name="content">校验后的新定义。</param>
    /// <returns>成功写入返回真，版本已改变返回假；存储不可用时抛出异常。</returns>
    Task<bool> TryWriteAsync(string? expected, string content);
}
