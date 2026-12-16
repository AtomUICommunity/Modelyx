using CommunityToolkit.Mvvm.ComponentModel;
using Modeling.Domain.Documents;
using Modeling.Persistence.Repository.Collaboration;
using Modeling.Workbench.Services;

namespace Modeling.Workbench.ViewModels;

public sealed partial class WorkbenchViewModel
{
    private string? _sharedModelId;
    private bool _isSharedWorkingCopy;
    private string? _draftOrigin;

    /// <summary>团队工作副本的服务与身份库标识；普通本地文档在首次显式提交前为空。</summary>
    internal string? SharedOrigin { get; private set; }

    /// <summary>远程文件的逻辑位置，绝不作为本地读写路径。</summary>
    internal string? SharedRelativePath { get; private set; }

    /// <summary>按当前平台选择只读工程目录，调用方负责释放授权范围。</summary>
    internal Task<ISelectedProjectDirectory?> PickSharedDirectoryAsync() => _platformService.PickProjectDirectoryAsync();

    /// <summary>目录导入仅处理工作台支持的模型文档。</summary>
    internal static bool IsSharedFile(string path) =>
        NativeExtensions.Contains(Path.GetExtension(path)) || path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>在本地解析工程成员，生成团队规范快照，不把本机绝对路径登记为模型的保存位置。</summary>
    internal string? ReadSharedFile(string path, string text)
    {
        ModelDocument? model;
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            var loaded = _serializer.DeserializeFromJson(text);
            model = loaded.IsFutureSchemaVersion ? null : loaded.Document;
        }
        else model = _pdImporter.ImportFromXml(text, Path.GetFileName(path)).Document;
        return model is null ? null : SerializeSharedModel(model);
    }

    /// <summary>当前新建向导由团队入口打开，完成后建立等待首次提交的共享草稿。</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NewModelDialogTitle))] private bool _isCreatingSharedModel;

    /// <summary>标明新建模型会成为团队草稿或普通本地文档。</summary>
    public string NewModelDialogTitle => IsCreatingSharedModel ? "新建共享模型" : "新建模型";

    /// <summary>当前会话已读取或提交的团队版本。0 用于新建模型。</summary>
    internal int SharedBaseVersion { get; private set; }

    /// <summary>复用正常新建向导和全部模型类型，以共享草稿模式打开。</summary>
    internal void ShowNewSharedModel(string origin)
    {
        ShowNewModel();
        _draftOrigin = origin;
        IsCreatingSharedModel = true;
    }

    /// <summary>分配并保留团队模型标识，提交重试使用同一个目标。</summary>
    internal string GetSharedModelId(string origin)
    {
        if (IsHistoricalPreview) throw new InvalidOperationException("历史快照不能直接提交。");
        if (SharedOrigin is not null && SharedOrigin != origin)
            throw new InvalidOperationException("请切换回文档所属的团队再提交。");
        SharedOrigin = origin;
        return _sharedModelId ??= Guid.NewGuid().ToString("N");
    }

    /// <summary>将提交时的模型快照序列化，不上传本地快照历史或本地锁状态。</summary>
    internal string SerializeSharedModel(ModelDocument snapshot)
    {
        ModelDocument copy = snapshot.Clone();
        copy.Revisions.Clear();
        copy.CheckedOutBy = null;
        copy.CurrentUserRole = "Architect";
        copy.ActiveBranch = "main";
        return _serializer.SerializeToJson(copy);
    }

    /// <summary>历史快照以独立只读页签打开，不复用或覆盖同版本的本地编辑副本。</summary>
    internal void PreviewRevision(SharedModelSnapshot snapshot, string origin)
    {
        var loaded = _serializer.DeserializeFromJson(snapshot.DocumentJson);
        if (loaded.Document is not { } content || loaded.IsFutureSchemaVersion)
            throw new InvalidOperationException("此历史版本无法打开。");
        content.CurrentUserRole = "Reviewer";
        content.DisplayName += $"（历史 v1.{snapshot.Model.Version} · 只读）";
        var opened = OpenDocument(content, null, null, loaded.Diagnostics, prepare: vm =>
        {
            vm.SharedOrigin = origin;
            vm.IsHistoricalPreview = true;
        });
        opened.StatusMessage = "正在预览历史快照，团队最新版本及未提交编辑保持不变。";
    }

    /// <summary>禁止将历史页签作为共享模型直接提交。</summary>
    internal bool IsHistoricalPreview { get; private set; }

    /// <summary>打开仓库最新模型，已有同版本页签直接聚焦，旧版本与未提交编辑保持可访问。</summary>
    internal WorkbenchViewModel OpenSharedModel(SharedModelSnapshot snapshot, string origin)
    {
        SharedModelSummary model = snapshot.Model;
        var alreadyOpen = Workspace.Documents.FirstOrDefault(document =>
            document.SharedOrigin == origin && document._sharedModelId == model.Id && document.SharedBaseVersion == model.Version);
        if (alreadyOpen is not null)
        {
            Workspace.Open(alreadyOpen);
            return alreadyOpen;
        }

        var loaded = _serializer.DeserializeFromJson(snapshot.DocumentJson);
        if (loaded.Document is not { } content || loaded.IsFutureSchemaVersion)
            throw new InvalidOperationException("该共享模型无法由当前版本打开。");

        var opened = OpenDocument(content, null, null, loaded.Diagnostics, prepare: document =>
        {
            document.SharedOrigin = origin;
            document.SharedRelativePath = model.RelativePath;
            document._sharedModelId = model.Id;
            document._isSharedWorkingCopy = true;
            document.SharedBaseVersion = model.Version;
        });
        opened.StatusMessage = $"已打开共享模型“{model.Name}” v1.{model.Version}。";
        return opened;
    }

    /// <summary>记录服务器接受的版本，只有当前内容仍与已提交快照一致时才清除共享工作副本的脏标记。</summary>
    internal void SetSharedCommitVersion(SharedModelSummary summary, ModelDocument snapshot)
    {
        SharedRelativePath = summary.RelativePath;
        SharedBaseVersion = summary.Version;
        if (_isSharedWorkingCopy && ReferenceEquals(snapshot, CurrentDocument)) _session.MarkSaved();
        StatusMessage = $"已提交共享模型“{DocumentDisplayName}” v1.{summary.Version}。";
    }
}
