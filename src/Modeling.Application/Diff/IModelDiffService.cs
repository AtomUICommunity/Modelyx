using Modeling.Application.Contracts;
using Modeling.Domain.Documents;

namespace Modeling.Application.Diff;

/// <summary>
/// 定义模型版本比较与数据库目录快照差异分析契约。
/// </summary>
public interface IModelDiffService
{
    /// <summary>
    /// 将来源模型文档与当前文档按指定策略（优先稳定 ID 或限定名）进行差异比较。
    /// </summary>
    /// <param name="currentDocument">当前工作台中的目标模型文档。</param>
    /// <param name="incomingDocument">待比较的来源模型文档。</param>
    /// <param name="strategy">匹配策略。</param>
    /// <param name="sourceTitle">来源展示标题。</param>
    /// <returns>包含新增、修改、删除及待确认条目的差异结果。</returns>
    ModelDiffResult CompareDocuments(
        ModelDocument currentDocument,
        ModelDocument incomingDocument,
        DiffMatchStrategy strategy,
        string sourceTitle);

    /// <summary>
    /// 将逆向读取得到的数据库目录快照与当前文档按方言限定名进行差异比较，并识别疑似表重命名歧义。
    /// </summary>
    /// <param name="currentDocument">当前工作台中的模型文档。</param>
    /// <param name="snapshot">数据库目录快照。</param>
    /// <returns>包含差异条目与统计信息的比较结果。</returns>
    ModelDiffResult CompareWithSnapshot(ModelDocument currentDocument, DatabaseCatalogSnapshot snapshot);
}
