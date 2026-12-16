using Modeling.Domain.Documents;

namespace Modeling.Application.Transform;

/// <summary>
/// 定义物理数据模型（PDM）向面向对象模型（OOM / UML 类图）正向转换的契约。
/// </summary>
public interface IPhysicalToOomTransformer
{
    /// <summary>
    /// 将文档中的物理表、列与外键映射为 UML 类、属性、导航集合属性及关联/组合关系，并生成 UML 类图。
    /// </summary>
    /// <param name="document">包含物理表的源文档。</param>
    /// <returns>包含新生成 UML 分类器与类图纸的文档副本。</returns>
    ModelDocument Transform(ModelDocument document);
}
