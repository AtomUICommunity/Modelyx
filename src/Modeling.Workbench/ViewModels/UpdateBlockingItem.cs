namespace Modeling.Workbench.ViewModels;

/// <summary>表示阻止立即重启并安装桌面更新的单项原因，支持点击定位到对应模型页签。</summary>
public sealed class UpdateBlockingItem
{
    /// <summary>创建一条更新前阻塞项说明。</summary>
    /// <param name="title">阻塞项主标题，例如未保存模型的页签名称或弹窗名称。</param>
    /// <param name="reason">具体的阻塞原因说明。</param>
    /// <param name="document">关联的工作台页签；若为全局窗口阻塞则为空。</param>
    /// <param name="needsLocalSave">该项是否可通过「全部保存」直接落盘保存。</param>
    public UpdateBlockingItem(string title, string reason, WorkbenchViewModel? document = null, bool needsLocalSave = false)
    {
        Title = title;
        Reason = reason;
        Document = document;
        NeedsLocalSave = needsLocalSave;
    }

    /// <summary>阻塞项标题。</summary>
    public string Title { get; }

    /// <summary>阻塞原因简述。</summary>
    public string Reason { get; }

    /// <summary>关联的模型文档页签，非空时允许用户点击直达。</summary>
    public WorkbenchViewModel? Document { get; }

    /// <summary>是否属于可直接批量保存的本地修改文档。</summary>
    public bool NeedsLocalSave { get; }

    /// <summary>是否支持点击条目跳转到对应页签。</summary>
    public bool CanLocate => Document is not null;

    /// <summary>右侧辅助行动文案。</summary>
    public string ActionHint => CanLocate ? "点击定位 →" : "需先处理";
}
