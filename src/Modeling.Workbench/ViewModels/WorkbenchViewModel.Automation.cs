using Modeling.Domain.Documents;
using Modeling.Application.Diff;

namespace Modeling.Workbench.ViewModels;

/// <summary>向自动化宿主提供最小的会话边界，禁止跳过撤销、角色、历史版本和团队来源检查。</summary>
public sealed partial class WorkbenchViewModel
{
    /// <summary>只报告是否属于团队，不暴露服务地址、会话或凭据。</summary>
    public bool IsTeamDocument => SharedOrigin is not null || _isSharedWorkingCopy;

    /// <summary>自动化服务打开已在授权目录内解析过的模型副本，不获取系统的原路径保存权限。</summary>
    public void OpenAutomationCopy(ModelDocument model) => OpenDocument(model.Clone(), null, null, []);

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
