namespace Modeling.Workbench.Services;

/// <summary>
/// 定义工作台与宿主平台（Windows、Linux、macOS 桌面及浏览器 WASM）交互的抽象边界，
/// 统一封装跨平台文件打开/保存、剪贴板复制与暗亮主题切换能力。
/// </summary>
public interface IWorkbenchPlatformService
{
    /// <summary>宿主是否可让用户一次选择工程根目录并读取其文件。</summary>
    bool CanSelectProjectDirectory => false;

    /// <summary>打开本地目录选择器。取消或宿主不可用时返回空。</summary>
    /// <returns>临时的目录读取范围，由调用方在打开工程结束后释放。</returns>
    Task<ISelectedProjectDirectory?> PickProjectDirectoryAsync() => Task.FromResult<ISelectedProjectDirectory?>(null);

    /// <summary>
    /// 弹出跨平台文件选择器并异步读取选中文本文件内容。
    /// </summary>
    /// <param name="title">文件选择对话框标题。</param>
    /// <param name="patterns">允许的文件通配符列表（例如 <c>*.json</c>、<c>*.pdm</c>、<c>*.sql</c>）。</param>
    /// <returns>若用户确认选择则返回文件名、可选本地路径及文本内容，取消时返回 <c>null</c>。</returns>
    Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(string title, IReadOnlyList<string> patterns);

    /// <summary>
    /// 弹出跨平台保存对话框（桌面写入磁盘，WASM 触发浏览器文件保存）并写出文本内容。
    /// </summary>
    /// <param name="title">保存对话框标题。</param>
    /// <param name="suggestedFileName">建议默认文件名。</param>
    /// <param name="defaultExtension">默认扩展名（不带前导点，例如 <c>json</c> 或 <c>sql</c>）。</param>
    /// <param name="content">待写入的 UTF-8 文本内容。</param>
    /// <returns>若成功保存则返回文件名及可选本地路径，取消时返回 <c>null</c>。</returns>
    Task<(string FileName, string? LocalPath)?> SaveTextFileAsync(
        string title,
        string suggestedFileName,
        string defaultExtension,
        string content);

    /// <summary>在桌面以文件选择器保存或在浏览器触发指定类型文件的下载。</summary>
    /// <param name="title">保存选择器的标题。</param>
    /// <param name="suggestedFileName">带扩展名的建议文件名。</param>
    /// <param name="defaultExtension">文件默认扩展名。</param>
    /// <param name="mediaType">浏览器用于下载的 MIME 类型。</param>
    /// <param name="content">文件的原始字节。</param>
    /// <returns>成功保存后的实际文件名或取消时的空值。</returns>
    Task<string?> SaveBinaryFileAsync(string title, string suggestedFileName, string defaultExtension, string mediaType, byte[] content);

    /// <summary>
    /// 将指定文本异步复制到宿主系统剪贴板。
    /// </summary>
    /// <param name="text">待复制的文本内容。</param>
    /// <returns>复制是否成功执行。</returns>
    Task<bool> CopyToClipboardAsync(string text);

    /// <summary>
    /// 动态切换 AtomUI Ant Design 全局明暗主题外观。
    /// </summary>
    /// <param name="isDarkMode"><c>true</c> 切换为暗色主题，<c>false</c> 切换为亮色主题。</param>
    /// <returns>表示主题切换完成的异步任务。</returns>
    Task SetDarkModeAsync(bool isDarkMode);
}
