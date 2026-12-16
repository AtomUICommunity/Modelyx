using Modeling.Domain.Documents;

namespace Modeling.Application.Transform;

/// <summary>
/// 定义概念数据模型（CDM）向逻辑数据模型（LDM）正向转换的契约，支持 DataItem 展开与 M:N 多对多关系自动拆解。
/// </summary>
public interface IConceptualToLogicalTransformer
{
    /// <summary>
    /// 将文档中的 CDM 概念实体、数据项、M:N/1:N 关系与继承转换为逻辑模型（LDM）并生成对应可视化逻辑图纸。
    /// </summary>
    /// <param name="document">包含 CDM 定义的源文档。</param>
    /// <returns>包含转换生成 LDM 对象及图纸的新文档副本。</returns>
    ModelDocument Transform(ModelDocument document);
}
