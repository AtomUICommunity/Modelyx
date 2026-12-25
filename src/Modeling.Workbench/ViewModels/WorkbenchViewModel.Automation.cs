using Modeling.Domain.Documents;
using Modeling.Application.Diff;

namespace Modeling.Workbench.ViewModels;

/// <summary>向自动化宿主提供最小的会话边界，禁止跳过撤销、角色、历史版本和团队来源检查。</summary>
public sealed partial class WorkbenchViewModel
{
    /// <summary>只报告是否属于团队，不暴露服务地址、会话或凭据。</summary>
    public bool IsTeamDocument => SharedOrigin is not null || _isSharedWorkingCopy;

    private string? _automationDirectory;

    /// <summary>返回活动工程的本地目录。成员沿用所属 PRJ 的目录，独立模型采用文件所在目录，团队和未落盘模型没有本地授权。</summary>
    public string? GetAutomationDirectory()
    {
        if (IsTeamDocument) return null;
        var owner = CurrentDocument.Kind == Modeling.Domain.Shared.ModelKind.Project ? this :
            Workspace.ProjectMemberSessions.FirstOrDefault(pair => pair.Value == this).Key.Project ?? this;
        if (owner.IsTeamDocument) return null;
        // 目录导入的 PRJ 只有只读来源，不能把相对文件名解析到程序工作目录。
        string? path = owner._sourceFile;
        if (path is null || !Path.IsPathFullyQualified(path))
            path = owner._directoryProjectSource ?? owner._session.FilePath;
        return path is not null && Path.IsPathFullyQualified(path)
            ? Path.GetDirectoryName(path) : owner._automationDirectory;
    }

    /// <summary>自动化副本继承打开时的项目范围，但不获取覆盖原件的保存路径。</summary>
    public void OpenAutomationCopy(ModelDocument model) =>
        OpenDocument(model.Clone(), null, null, [], prepare: opened => opened._automationDirectory = GetAutomationDirectory());

    /// <summary>只加载内存比较结果，勾选、合并、引用检查、撤销沿用工作台同一套实现。</summary>
    public void PreviewAutomationDiff(ModelDocument proposed, DiffMatchStrategy strategy)
    {
        if (CurrentDocument.Kind != Modeling.Domain.Shared.ModelKind.Physical ||
            proposed.Kind != Modeling.Domain.Shared.ModelKind.Physical)
            throw new InvalidOperationException("当前只支持比较物理模型。");
        LoadDiffPreview(_diffService.CompareDocuments(CurrentDocument, proposed, strategy, "AI 模型比较"));
        SelectedBottomTabIndex = 2;
        IsBottomDrawerVisible = true;
        StatusMessage = $"已生成 {DiffItems.Count} 项变更预览，尚未应用。";
    }

    /// <summary>在原工作区按单步撤销方式应用编辑，身份、用户角色和来源由宿主维护。</summary>
    public void ApplyAutomationChanges(ModelDocument model)
    {
        if (_session.IsReadOnly || IsHistoricalPreview) throw new InvalidOperationException("当前模型只读。");
        if (CurrentDocument.Id != model.Id || CurrentDocument.Kind != model.Kind ||
            CurrentDocument.CurrentUserRole != model.CurrentUserRole ||
            CurrentDocument.GeneratedFromDocumentId != model.GeneratedFromDocumentId ||
            CurrentDocument.GeneratedFromKind != model.GeneratedFromKind)
            throw new InvalidOperationException("不能替换文档身份、角色或来源。");
        _session.ApplyImportedDocument(model, "AI 编辑模型");
    }
}
