using Modeling.Domain.Documents;

namespace Modeling.Application.Analysis;

/// <summary>
/// 定义跨模型血缘追溯与变更影响分析服务契约（对应 Impact and Lineage Analysis）。
/// </summary>
public interface IImpactAnalysisService
{
    /// <summary>
    /// 分析指定稳定标识的模型对象在 CDM、LDM、PDM、BPM、OOM 及图纸之间的全部上下游关联影响。
    /// </summary>
    /// <param name="document">多模型文档。</param>
    /// <param name="objectId">待分析的核心对象稳定标识。</param>
    /// <returns>受影响的上下游条目集合。</returns>
    IReadOnlyList<ImpactAnalysisItem> Analyze(ModelDocument document, string objectId);
}
