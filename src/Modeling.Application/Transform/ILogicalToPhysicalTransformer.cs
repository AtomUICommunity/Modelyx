using Modeling.Domain.Documents;

namespace Modeling.Application.Transform;

/// <summary>
/// 定义逻辑数据模型（LDM）向物理数据模型（PDM）正向转换的契约，转换结果须保留源对象溯源标识。
/// </summary>
public interface ILogicalToPhysicalTransformer
{
    /// <summary>
    /// 将文档中的逻辑实体、属性、标识符与逻辑关系转换为对应的物理表、列、键、外键及图纸布局。
    /// </summary>
    /// <param name="document">包含逻辑模型定义的源文档。</param>
    /// <returns>包含转换生成物理对象的更新后文档副本。</returns>
    ModelDocument Transform(ModelDocument document);
}
