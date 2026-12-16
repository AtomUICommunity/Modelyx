using Modeling.Domain.Documents;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义将内部模型文档反向导出为 标准 `.pdm` XML 文本的契约。
/// </summary>
public interface IPdmXmlExporter
{
    /// <summary>
    /// 将指定模型文档中的物理表、数据域、主键/唯一键、外键引用与物理图纸导出为 XML 格式字符串。
    /// </summary>
    /// <param name="document">待导出的模型文档。</param>
    /// <returns>标准 `.pdm` XML 文本。</returns>
    string ExportToPdmXml(ModelDocument document);
}
