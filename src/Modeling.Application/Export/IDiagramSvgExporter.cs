using Modeling.Domain.Documents;

namespace Modeling.Application.Export;

/// <summary>
/// 定义独立矢量 SVG（Scalable Vector Graphics）图纸导出器契约，支持高清晰度无损缩放导出任意模型图纸。
/// </summary>
public interface IDiagramSvgExporter
{
    /// <summary>
    /// 将指定图纸中的所有物理表、通用多模型节点、自由符号/批注、外键与关系连线渲染为标准独立 <c>.svg</c> XML 文档。
    /// </summary>
    /// <param name="document">所属多模型文档。</param>
    /// <param name="diagramId">待导出的图纸稳定标识。</param>
    /// <returns>标准 SVG XML 文本。</returns>
    string ExportDiagramToSvg(ModelDocument document, string diagramId);
}
