namespace Modeling.Workbench.ViewModels;

/// <summary>
/// 表示模型本地仓库（Repository）版本历史列表中的单个签入版本条目视图模型。
/// </summary>
public sealed class RevisionItemViewModel
{
    /// <summary>
    /// 初始化仓库版本条目视图模型。
    /// </summary>
    /// <param name="revisionId">版本唯一标识。</param>
    /// <param name="versionLabel">版本标签（如 v1.0）。</param>
    /// <param name="author">提交作者。</param>
    /// <param name="createdAtDisplay">本地化提交时间显示文本。</param>
    /// <param name="commitMessage">签入变更说明。</param>
    public RevisionItemViewModel(
        string revisionId,
        string versionLabel,
        string author,
        string createdAtDisplay,
        string commitMessage)
    {
        RevisionId = revisionId;
        VersionLabel = versionLabel;
        Author = author;
        CreatedAtDisplay = createdAtDisplay;
        CommitMessage = commitMessage;
    }

    /// <summary>获取版本唯一标识。</summary>
    public string RevisionId { get; }

    /// <summary>获取版本号标签。</summary>
    public string VersionLabel { get; }

    /// <summary>获取签入提交者。</summary>
    public string Author { get; }

    /// <summary>获取签入时间显示文本。</summary>
    public string CreatedAtDisplay { get; }

    /// <summary>获取版本变更说明。</summary>
    public string CommitMessage { get; }
}
