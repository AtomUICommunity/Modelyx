namespace Modeling.Workbench.ViewModels;

/// <summary>封装桌面更新在执行“退出并重启安装”前的就绪状态与具体阻塞清单。</summary>
public sealed class UpdateExitReadiness
{
    /// <summary>创建一次重启前就绪检查结果。</summary>
    /// <param name="items">当前阻止立即退出的全部项目；为空表示可立即安全重启。</param>
    /// <param name="hasLocalUnsavedDocuments">是否存在可通过一键全部保存处理的本地未保存模型。</param>
    /// <param name="hasAnyUnsavedDocuments">是否存在任意未保存修改（含新建或团队副本），可进入逐一确认关闭流程。</param>
    /// <param name="hasActiveModals">是否存在尚未关闭的模态编辑或向导弹窗。</param>
    /// <param name="hasSaveInProgress">是否存在尚未完成的异步保存任务。</param>
    public UpdateExitReadiness(
        IReadOnlyList<UpdateBlockingItem> items,
        bool hasLocalUnsavedDocuments,
        bool hasAnyUnsavedDocuments,
        bool hasActiveModals,
        bool hasSaveInProgress)
    {
        Items = items;
        HasLocalUnsavedDocuments = hasLocalUnsavedDocuments;
        HasAnyUnsavedDocuments = hasAnyUnsavedDocuments;
        HasActiveModals = hasActiveModals;
        HasSaveInProgress = hasSaveInProgress;
    }

    /// <summary>表示当前工作区无任何阻塞项、可直接退出并安装更新的常量实例。</summary>
    public static UpdateExitReadiness Ready { get; } = new([], false, false, false, false);

    /// <summary>当前阻止退出的具体清单。</summary>
    public IReadOnlyList<UpdateBlockingItem> Items { get; }

    /// <summary>是否存在可由「全部保存」直接处理的本地未保存模型。</summary>
    public bool HasLocalUnsavedDocuments { get; }

    /// <summary>是否存在任意未保存修改文档。</summary>
    public bool HasAnyUnsavedDocuments { get; }

    /// <summary>是否存在未关闭的编辑弹窗或文件向导。</summary>
    public bool HasActiveModals { get; }

    /// <summary>是否存在正在执行中的保存操作。</summary>
    public bool HasSaveInProgress { get; }

    /// <summary>是否没有任何阻塞项、可直接退出安装。</summary>
    public bool CanExitDirectly => Items.Count == 0;
}
