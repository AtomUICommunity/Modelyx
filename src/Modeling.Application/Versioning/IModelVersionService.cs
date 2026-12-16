using Modeling.Application.Diff;
using Modeling.Domain.Documents;
using Modeling.Domain.Versioning;

namespace Modeling.Application.Versioning;

/// <summary>
/// 定义模型本地仓库版本管理服务契约，支持签入版本快照、对比历史差异与回滚还原。
/// </summary>
public interface IModelVersionService
{
    /// <summary>
    /// 为当前模型文档创建一个新的命名版本快照并追加到版本历史集合中。
    /// </summary>
    /// <param name="document">当前模型文档。</param>
    /// <param name="versionLabel">版本标签（为空时自动按 <c>v1.N</c> 递增）。</param>
    /// <param name="author">签入作者。</param>
    /// <param name="commitMessage">签入变更说明。</param>
    /// <returns>新建的版本快照记录。</returns>
    ModelRevisionSnapshot CreateRevisionSnapshot(ModelDocument document, string? versionLabel, string author, string commitMessage);

    /// <summary>
    /// 对比指定历史版本与当前模型文档之间的结构差异。
    /// </summary>
    /// <param name="currentDocument">当前活动文档。</param>
    /// <param name="revision">历史版本快照。</param>
    /// <returns>模型差异比较结果。</returns>
    ModelDiffResult CompareWithRevision(ModelDocument currentDocument, ModelRevisionSnapshot revision);

    /// <summary>
    /// 从历史版本快照中还原文档状态（保留全部签入历史记录以免丢失审计轨迹）。
    /// </summary>
    /// <param name="currentDocument">当前活动文档。</param>
    /// <param name="revision">目标回滚版本快照。</param>
    /// <returns>还原后的模型文档；快照解析失败时返回 <c>null</c>。</returns>
    ModelDocument? RestoreRevision(ModelDocument currentDocument, ModelRevisionSnapshot revision);
}
