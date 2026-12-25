using System.Text;
using AtomUI;
using AtomUI.Theme;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Modeling.Workbench.Services;

/// <summary>
/// 基于 Avalonia <see cref="TopLevel"/> 的跨平台宿主服务实现，利用 <see cref="IStorageProvider"/> 与 AtomUI <see cref="IThemeManager"/>
/// 统一兼容 Windows、Linux、macOS 桌面与 WebAssembly 浏览器环境。
/// </summary>
public sealed class AvaloniaPlatformService : IWorkbenchPlatformService
{
    private readonly Func<Visual?> _rootVisualProvider;
    private readonly Action<string, string>? _downloadBrowserTextFile;
    private readonly Action<string, string, byte[]>? _downloadBrowserBinaryFile;
    private readonly Func<Task<ISelectedProjectDirectory?>>? _pickProjectDirectory;

    /// <summary>
    /// 使用宿主根视觉元素提供委托初始化 Avalonia 平台服务。
    /// </summary>
    /// <param name="rootVisualProvider">用于获取当前活动窗口或单视图宿主根元素的委托。</param>
    /// <param name="downloadBrowserTextFile">浏览器的文本下载委托，桌面宿主不传入。</param>
    /// <param name="downloadBrowserBinaryFile">浏览器原始文件下载委托，桌面宿主不传入。</param>
    /// <param name="pickProjectDirectory">可选的工程目录选择委托，桌面默认使用系统目录选择器。</param>
    public AvaloniaPlatformService(Func<Visual?> rootVisualProvider, Action<string, string>? downloadBrowserTextFile = null,
        Action<string, string, byte[]>? downloadBrowserBinaryFile = null, Func<Task<ISelectedProjectDirectory?>>? pickProjectDirectory = null)
    {
        _rootVisualProvider = rootVisualProvider ?? throw new ArgumentNullException(nameof(rootVisualProvider));
        _downloadBrowserTextFile = downloadBrowserTextFile;
        _downloadBrowserBinaryFile = downloadBrowserBinaryFile;
        _pickProjectDirectory = pickProjectDirectory;
    }

    /// <inheritdoc/>
    public bool CanSelectProjectDirectory => _pickProjectDirectory is not null || !OperatingSystem.IsBrowser();

    /// <inheritdoc/>
    public async Task<ISelectedProjectDirectory?> PickProjectDirectoryAsync()
    {
        if (_pickProjectDirectory is not null) return await _pickProjectDirectory();
        if (OperatingSystem.IsBrowser() || ResolveTopLevel()?.StorageProvider is not { CanPickFolder: true } provider) return null;
        var folders = await provider.OpenFolderPickerAsync(new() { Title = Localization.UiText.Get("ProjectFolderPicker"), AllowMultiple = false });
        using var folder = folders.FirstOrDefault();
        return folder?.TryGetLocalPath() is { } root ? await Task.Run(() => new DesktopProjectDirectory(root)) : null;
    }

    /// <summary>
    /// 调用 Avalonia 跨平台文件打开选择器并读取所选文件的 UTF-8 文本。
    /// </summary>
    /// <param name="title">对话框标题。</param>
    /// <param name="patterns">文件扩展名过滤模式。</param>
    /// <returns>读取成功时返回文件名、本地路径（WASM 为 <c>null</c>）及文本内容。</returns>
    public async Task<(string FileName, string? LocalPath, string Content)?> OpenTextFileAsync(
        string title,
        IReadOnlyList<string> patterns)
    {
        TopLevel? topLevel = ResolveTopLevel();
        if (topLevel?.StorageProvider is not { CanOpen: true } storageProvider)
        {
            return null;
        }

        IReadOnlyList<IStorageFile> files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localization.UiText.Translate(title),
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(Localization.UiText.Translate(title))
                {
                    Patterns = patterns
                },
                FilePickerFileTypes.All
            ]
        });

        IStorageFile? file = files.FirstOrDefault();
        if (file is null)
        {
            return null;
        }

        await using Stream stream = await file.OpenReadAsync();
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string content = await reader.ReadToEndAsync();
        string? localPath = file.TryGetLocalPath();
        return (file.Name, localPath, content);
    }

    /// <summary>
    /// 通过文件保存选择器或浏览器下载回调保存原始 UTF-8 文本。
    /// </summary>
    /// <param name="title">保存对话框标题。</param>
    /// <param name="suggestedFileName">默认文件名。</param>
    /// <param name="defaultExtension">默认扩展名。</param>
    /// <param name="content">待保存的文本内容。</param>
    /// <returns>成功保存后的文件名与可选本地路径。</returns>
    public async Task<(string FileName, string? LocalPath)?> SaveTextFileAsync(
        string title,
        string suggestedFileName,
        string defaultExtension,
        string content)
    {
        if (_downloadBrowserTextFile is not null)
        {
            // 浏览器直接接收字符串，避免 Avalonia 的浏览器流回退将写入的块对象转成文字。
            _downloadBrowserTextFile(suggestedFileName, content);
            return (suggestedFileName, null);
        }

        IStorageFile? file = await PickDestinationAsync(title, suggestedFileName, defaultExtension);

        if (file is null)
        {
            return null;
        }

        await using Stream stream = await file.OpenWriteAsync();
        // 覆盖已有文件时截断旧内容尾部，避免残留字节破坏 JSON/SQL 文件
        if (stream.CanSeek)
        {
            stream.SetLength(0);
        }

        await using StreamWriter writer = new(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        await writer.WriteAsync(content);
        await writer.FlushAsync();

        return (file.Name, file.TryGetLocalPath());
    }

    /// <inheritdoc />
    public async Task<string?> SaveBinaryFileAsync(string title, string suggestedFileName, string defaultExtension, string mediaType, byte[] content)
    {
        if (_downloadBrowserBinaryFile is not null)
        {
            _downloadBrowserBinaryFile(suggestedFileName, mediaType, content);
            return suggestedFileName;
        }

        IStorageFile? file = await PickDestinationAsync(title, suggestedFileName, defaultExtension);
        if (file is null)
        {
            return null;
        }
        await using Stream stream = await file.OpenWriteAsync();
        if (stream.CanSeek)
        {
            stream.SetLength(0);
        }
        await stream.WriteAsync(content);
        return file.Name;
    }

    /// <summary>选择要保存的文件，沿用宿主的同名覆盖询问。</summary>
    /// <param name="title">选择器标题。</param>
    /// <param name="suggestedFileName">默认文件名。</param>
    /// <param name="defaultExtension">用于过滤的文件扩展名。</param>
    /// <returns>已选文件，取消或宿主无法写入时返回空。</returns>
    private async Task<IStorageFile?> PickDestinationAsync(string title, string suggestedFileName, string defaultExtension)
    {
        if (ResolveTopLevel()?.StorageProvider is not { CanSave: true } storageProvider)
        {
            return null;
        }

        return await storageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Localization.UiText.Translate(title),
            SuggestedFileName = suggestedFileName,
            DefaultExtension = defaultExtension,
            ShowOverwritePrompt = true,
            FileTypeChoices =
            [
                new FilePickerFileType(Localization.UiText.Format("FileExtension", defaultExtension.ToUpperInvariant()))
                {
                    Patterns = [$"*.{defaultExtension}"]
                },
                FilePickerFileTypes.All
            ]
        });
    }

    /// <summary>
    /// 将指定文本写入宿主系统剪贴板。
    /// </summary>
    /// <param name="text">要复制的文本。</param>
    /// <returns>成功返回 <c>true</c>，剪贴板不可用时返回 <c>false</c>。</returns>
    public async Task<bool> CopyToClipboardAsync(string text)
    {
        TopLevel? topLevel = ResolveTopLevel();
        if (topLevel?.Clipboard is null)
        {
            return false;
        }

        await topLevel.Clipboard.SetTextAsync(text);
        return true;
    }

    /// <summary>
    /// 同步切换 Avalonia <see cref="ThemeVariant"/> 与 AtomUI <see cref="IThemeManager"/> 的明/暗外观模式，
    /// 确保菜单、按钮、折叠面板、标签页与下拉框在暗色和亮色主题下均具备一致对比度。
    /// </summary>
    /// <param name="isDarkMode"><c>true</c> 为暗黑模式，<c>false</c> 为明亮模式。</param>
    /// <returns>异步任务。</returns>
    public async Task SetDarkModeAsync(bool isDarkMode)
    {
        global::Avalonia.Application? app = global::Avalonia.Application.Current;
        if (app is null)
        {
            return;
        }

        ThemeVariant targetVariant = isDarkMode ? ThemeVariant.Dark : ThemeVariant.Light;
        if (Dispatcher.UIThread.CheckAccess())
        {
            app.RequestedThemeVariant = targetVariant;
        }
        else
        {
            await Dispatcher.UIThread.InvokeAsync(() => app.RequestedThemeVariant = targetVariant);
        }

        IThemeManager? themeManager = app.GetThemeManager();
        if (themeManager is null)
        {
            return;
        }

        ThemeAppearance appearance = isDarkMode ? ThemeAppearance.Dark : ThemeAppearance.Light;
        // AtomUI 用默认主题启动时只有 CurrentTheme，首次显式切换前 CurrentSelection 为空。
        // 此时也必须提交外观，否则窗口仍使用浅色资源，只有工作台自绘背景进入暗色。
        ThemeSelection? selection = themeManager.CurrentSelection;
        if (selection is null && themeManager.CurrentTheme is { } current)
        {
            selection = ThemeSelection.Of(current.Language, current.Variant.Style)
                .WithTheme(current.ThemeId).WithDensity(current.Variant.Density);
        }

        if (selection is null) return;
        var result = await themeManager.ApplyAsync(selection.WithAppearance(appearance));
        if (result.Status == ThemeTransitionStatus.Failed)
            throw new InvalidOperationException("无法切换 AtomUI 控件外观。", result.Exception);
    }

    /// <summary>
    /// 从根视觉元素解析当前宿主 <see cref="TopLevel"/> 实例。
    /// </summary>
    /// <returns>当前顶层视图宿主；尚未挂载视觉树时返回 <c>null</c>。</returns>
    private TopLevel? ResolveTopLevel()
    {
        Visual? visual = _rootVisualProvider();
        if (visual is TopLevel top)
        {
            return top;
        }

        return visual is null ? null : TopLevel.GetTopLevel(visual);
    }
}
