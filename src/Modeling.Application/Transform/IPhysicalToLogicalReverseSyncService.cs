using Modeling.Domain.Documents;

namespace Modeling.Application.Transform;

/// <summary>
/// 定义物理数据模型向逻辑模型与概念模型反向同步（PDM → LDM → CDM 双向更新同步）服务契约。
/// </summary>
public interface IPhysicalToLogicalReverseSyncService
{
    /// <summary>
    /// 将 PDM 物理表及列的修改反向同步到 LDM 逻辑实体与 CDM 概念实体（优先按 <c>SourceObjectId</c> 精准更新，未映射表自动新建），返回同步统计说明。
    /// </summary>
    /// <param name="document">目标多模型文档工作副本。</param>
    /// <returns>同步统计摘要文本。</returns>
    string ReverseSyncPhysicalToLogicalAndConceptual(ModelDocument document);
}
