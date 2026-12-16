using Modeling.Domain.Documents;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义 多模型原生 XML（<c>.cdm</c> / <c>.ldm</c> / <c>.bpm</c> / <c>.oom</c> / <c>.prj</c>）导出器契约。
/// </summary>
public interface IMultiFormatXmlExporter
{
    /// <summary>导出概念数据模型为 <c>.cdm</c> XML 文本。</summary>
    /// <param name="document">源多模型文档。</param>
    /// <returns>标准 CDM XML 字符串。</returns>
    string ExportCdmXml(ModelDocument document);

    /// <summary>导出逻辑数据模型为 <c>.ldm</c> XML 文本。</summary>
    /// <param name="document">源多模型文档。</param>
    /// <returns>标准 LDM XML 字符串。</returns>
    string ExportLdmXml(ModelDocument document);

    /// <summary>导出业务流程模型为 <c>.bpm</c> XML 文本。</summary>
    /// <param name="document">源多模型文档。</param>
    /// <returns>标准 BPM XML 字符串。</returns>
    string ExportBpmXml(ModelDocument document);

    /// <summary>导出面向对象模型为 <c>.oom</c> XML 文本。</summary>
    /// <param name="document">源多模型文档。</param>
    /// <returns>标准 OOM XML 字符串。</returns>
    string ExportOomXml(ModelDocument document);

    /// <summary>导出多模型项目依赖为 <c>.prj</c> XML 文本。</summary>
    /// <param name="document">源多模型文档。</param>
    /// <returns>标准 PRJ XML 字符串。</returns>
    string ExportPrjXml(ModelDocument document);
}
