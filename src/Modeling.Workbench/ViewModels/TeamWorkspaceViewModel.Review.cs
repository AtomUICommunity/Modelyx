using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Modeling.Persistence.Repository.Collaboration;

namespace Modeling.Workbench.ViewModels;

public sealed partial class TeamWorkspaceViewModel
{
    /// <summary>目录权限按来源模型实际的父目录递归生效。</summary>
    [ObservableProperty] private bool _applyToFolder;
    /// <summary>当前选中的历史记录，切换文件后不可沿用。</summary>
    [ObservableProperty] private SharedModelRevision? _selectedRevision;
    /// <summary>仅对管理员展示服务端返回的待审快照。</summary>
    [ObservableProperty] private ReviewSnapshot? _pendingReview;

    /// <summary>仅管理员可以为普通成员配置当前文件或其父文件夹。</summary>
    [RelayCommand]
    private Task SetAccessAsync(string mode) => RunAsync(async client =>
    {
        if (SelectedMember is not { IsAdmin: false } member || !IsAdmin || SelectedModel is not { } model) return;
        bool folder = ApplyToFolder;
        await client.AccessAsync(model.Id, new(Guid.Parse(member.Id), mode, folder));
        Status = $"已更新 {member.UserName} 对「{model.Name}」{(folder ? "所在文件夹" : "文件")}的权限。";
    });

    /// <summary>下载历史版本到独立只读页签。</summary>
    [RelayCommand]
    private Task PreviewRevisionAsync() => RunAsync(async client =>
    {
        if (SelectedRevision is not { } revision || SelectedModel is not { } model || workspace.ActiveDocument is not { } host) return;
        var snapshot = await client.RevisionAsync(model.Id, new(revision.Version, model.Version));
        host.PreviewRevision(snapshot, Origin);
        IsOpen = false;
    });

    /// <summary>恢复只追加版本，不重置正在编辑的页签或基线。</summary>
    [RelayCommand]
    private Task RestoreRevisionAsync() => RunAsync(async client =>
    {
        if (!IsAdmin || SelectedRevision is not { } revision || SelectedModel is not { } model) return;
        var result = await client.RestoreAsync(model.Id, new(revision.Version, model.Version));
        await RefreshDirectoryAsync(client);
        if (SelectedModel?.Id == model.Id) History = await client.HistoryAsync(model.Id);
        Status = $"已将 {revision.Version} 恢复至新版本 v1.{result.Version}，请打开最新版本。";
    });

    /// <summary>送审不更新本地提交基线，批准前不修改共享文件。</summary>
    [RelayCommand]
    private Task SendReviewAsync() => RunAsync(async client =>
    {
        if (_commitTarget is not { } document || !workspace.Documents.Contains(document) || document.SharedBaseVersion == 0)
        {
            Status = "请从团队目录打开已发布的文件后送审。";
            return;
        }
        await client.StageAsync(document.GetSharedModelId(Origin), new(document.SharedBaseVersion, CommitMessage.Trim(),
            document.SerializeSharedModel(document.CurrentDocument), document.SharedRelativePath));
        CancelCommit();
        await RefreshSubscriptionAsync(client);
        Status = "已送审，团队当前版本未改变。审批完成后请打开最新版本。";
    });

    /// <summary>审批前显示作者、变更说明及待发布的完整模型 JSON。</summary>
    [RelayCommand]
    private Task ReadReviewAsync() => RunAsync(async client =>
    {
        PendingReview = null;
        if (!IsAdmin || SelectedModel is not { } model) return;
        var review = await client.PendingAsync(model.Id);
        if (SelectedModel == model) PendingReview = review;
    });

    /// <summary>审批携带快照标识和原基线，拒绝错批和过期提交。</summary>
    [RelayCommand]
    private Task DecideReviewAsync(string decision) => RunAsync(async client =>
    {
        if (!IsAdmin || SelectedModel is not { } model || PendingReview is not { } review) return;
        var result = await client.DecideAsync(model.Id, new(review.Id, decision == "approve"));
        PendingReview = null;
        await RefreshDirectoryAsync(client);
        Status = decision == "approve" ? $"已批准并发布 v1.{result.Version}。" : "已拒绝该变更，未修改已发布版本。";
    });
}
