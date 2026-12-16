namespace Modeling.Workbench.ViewModels;

public sealed partial class ModelWorkspaceViewModel
{
    /// <summary>同一窗口的所有文档共享一个更新面板。浏览器和 MCP 附带的工作台不启动桌面订阅。</summary>
    public DesktopUpdateViewModel Updates { get; } = new();

    /// <summary>仅在工作台没有模态编辑、文件操作或引导时显示主动提醒。</summary>
    internal bool CanPromptUpdate() => !IsAppearanceOpen && !Team.IsOpen && !Ai.IsOpen && !IsOpeningProjectDirectory
        && ActiveDocument is { } doc && !doc.IsFileDialogOpen && !doc.IsTablePropertiesOpen
        && !doc.IsCheckModelOpen && !doc.PrintPreview.IsOpen && !doc.IsDatabaseGenerationOpen
        && !doc.IsObjectPropertiesOpen && !doc.IsQuickPaletteOpen && !doc.IsModelGenerationOrRenameOpen;
}
