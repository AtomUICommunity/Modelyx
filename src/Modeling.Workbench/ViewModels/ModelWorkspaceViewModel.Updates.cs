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

    /// <summary>检查当前工作区是否具备立即重启安装更新的条件，并列出具体的未保存模型或未关闭弹窗。</summary>
    /// <returns>结构化的就绪状态与可点击定位的阻塞项清单。</returns>
    internal UpdateExitReadiness InspectUpdateReadiness()
    {
        var items = new List<UpdateBlockingItem>();
        bool hasLocalUnsaved = false;
        bool hasAnyUnsaved = false;
        bool hasSaveInProgress = false;
        bool hasActiveModals = false;

        foreach (var doc in Documents)
        {
            if (doc.IsSaveInProgress)
            {
                hasSaveInProgress = true;
                items.Add(new UpdateBlockingItem(doc.DocumentDisplayName, "正在写入保存，请等待完成", doc));
                continue;
            }
            if (doc.HasUnsavedChanges)
            {
                hasAnyUnsaved = true;
                bool local = doc.NeedsLocalSave;
                if (local) hasLocalUnsaved = true;
                string reason = local ? "有未保存修改" : "团队工作副本有未提交修改";
                items.Add(new UpdateBlockingItem(doc.DocumentDisplayName, reason, doc, needsLocalSave: local));
            }
        }

        if (IsAppearanceOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("外观与偏好设置", "请先关闭设置面板")); }
        if (Team.IsOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("团队工作区面板", "请先关闭团队面板")); }
        if (Ai.IsOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("AI / MCP 服务面板", "请先关闭 AI 面板")); }
        if (IsOpeningProjectDirectory) { hasActiveModals = true; items.Add(new UpdateBlockingItem("打开工程目录", "正在加载工程成员，请等待完成")); }

        if (ActiveDocument is { } active)
        {
            if (active.IsFileDialogOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("文件对话框", "请先完成或取消当前文件操作", active)); }
            if (active.IsTablePropertiesOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("表属性窗口", "请先应用或关闭表属性弹窗", active)); }
            if (active.IsObjectPropertiesOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("对象/实体属性窗口", "请先应用或关闭实体属性弹窗", active)); }
            if (active.IsConnectionEditOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("连线/关系编辑弹窗", "请先确认或取消关系修改", active)); }
            if (active.IsCheckModelOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("模型检查窗口", "请先关闭模型检查窗口", active)); }
            if (active.PrintPreview.IsOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("打印预览", "请先关闭打印预览", active)); }
            if (active.IsDatabaseGenerationOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("数据库生成向导", "请先关闭数据库生成向导", active)); }
            if (active.IsModelGenerationOrRenameOpen) { hasActiveModals = true; items.Add(new UpdateBlockingItem("模型生成/重命名向导", "请先完成或取消当前向导", active)); }
        }

        return new UpdateExitReadiness(items, hasLocalUnsaved, hasAnyUnsaved, hasActiveModals, hasSaveInProgress);
    }

    /// <summary>在重启安装更新前执行一次「全部保存」并返回是否仍有未保存修改。</summary>
    /// <returns>若所有打开模型均无未保存修改则返回 <c>true</c>。</returns>
    internal async Task<bool> SaveAllForUpdateAsync()
    {
        if (SaveAllCommand.CanExecute(null))
        {
            await SaveAllCommand.ExecuteAsync(null);
        }
        return Documents.All(d => !d.HasUnsavedChanges && !d.IsSaveInProgress);
    }
}
