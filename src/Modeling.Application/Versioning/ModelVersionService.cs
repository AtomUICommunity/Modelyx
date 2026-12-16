using Modeling.Application.Contracts;
using Modeling.Application.Diff;
using Modeling.Domain.Documents;
using Modeling.Domain.Versioning;

namespace Modeling.Application.Versioning;

/// <summary>
/// 本地模型仓库版本服务实现，基于文档 JSON 序列化与差异引擎提供 Check-In、Compare 与 Rollback 能力。
/// </summary>
public sealed class ModelVersionService : IModelVersionService
{
    private readonly IDocumentSerializer _serializer;
    private readonly IModelDiffService _diffService;

    /// <summary>
    /// 初始化模型仓库版本服务实例。
    /// </summary>
    /// <param name="serializer">文档 JSON 序列化器。</param>
    /// <param name="diffService">模型差异比较服务。</param>
    public ModelVersionService(IDocumentSerializer serializer, IModelDiffService diffService)
    {
        _serializer = serializer ?? throw new ArgumentNullException(nameof(serializer));
        _diffService = diffService ?? throw new ArgumentNullException(nameof(diffService));
    }

    /// <summary>
    /// 创建当前模型文档的干净版本快照（排除历史 Revisions 嵌套以防止快照指数膨胀）。
    /// </summary>
    /// <param name="document">当前模型文档。</param>
    /// <param name="versionLabel">版本标签。</param>
    /// <param name="author">提交作者。</param>
    /// <param name="commitMessage">提交说明。</param>
    /// <returns>新生成的版本快照对象。</returns>
    public ModelRevisionSnapshot CreateRevisionSnapshot(
        ModelDocument document,
        string? versionLabel,
        string author,
        string commitMessage)
    {
        ArgumentNullException.ThrowIfNull(document);

        // 剥离历史版本集合后再序列化，避免快照体积呈指数增长
        ModelDocument cleanCopy = document.Clone();
        cleanCopy.Revisions.Clear();

        string label = string.IsNullOrWhiteSpace(versionLabel)
            ? $"v1.{document.Revisions.Count}"
            : versionLabel.Trim();

        return new ModelRevisionSnapshot
        {
            RevisionId = Guid.NewGuid().ToString("N"),
            VersionLabel = label,
            Author = string.IsNullOrWhiteSpace(author) ? "Architect" : author.Trim(),
            CreatedAtUtc = DateTimeOffset.UtcNow,
            CommitMessage = string.IsNullOrWhiteSpace(commitMessage) ? "常规模型签入" : commitMessage.Trim(),
            SnapshotJson = _serializer.SerializeToJson(cleanCopy)
        };
    }

    /// <summary>
    /// 将历史快照反序列化并与当前文档执行结构差异比对。
    /// </summary>
    /// <param name="currentDocument">当前活动文档。</param>
    /// <param name="revision">历史版本快照。</param>
    /// <returns>结构差异列表。</returns>
    public ModelDiffResult CompareWithRevision(ModelDocument currentDocument, ModelRevisionSnapshot revision)
    {
        ArgumentNullException.ThrowIfNull(currentDocument);
        ArgumentNullException.ThrowIfNull(revision);

        DocumentLoadResult loaded = _serializer.DeserializeFromJson(revision.SnapshotJson);
        if (loaded.Document is null)
        {
            return new ModelDiffResult();
        }

        return _diffService.CompareDocuments(
            loaded.Document,
            currentDocument,
            DiffMatchStrategy.ByStableId,
            $"仓库版本对比 ({revision.VersionLabel} → 当前)");
    }

    /// <summary>
    /// 从历史快照恢复文档内容，同时保留当前的版本历史列表以便后续继续追溯或再次回滚。
    /// </summary>
    /// <param name="currentDocument">当前活动文档。</param>
    /// <param name="revision">目标历史版本快照。</param>
    /// <returns>恢复后的模型文档；快照损坏时返回 <c>null</c>。</returns>
    public ModelDocument? RestoreRevision(ModelDocument currentDocument, ModelRevisionSnapshot revision)
    {
        ArgumentNullException.ThrowIfNull(currentDocument);
        ArgumentNullException.ThrowIfNull(revision);

        DocumentLoadResult loaded = _serializer.DeserializeFromJson(revision.SnapshotJson);
        if (loaded.Document is null)
        {
            return null;
        }

        ModelDocument restored = loaded.Document.Clone();
        restored.Revisions = currentDocument.Revisions.Select(r => r.Clone()).ToList();
        return restored;
    }
}
