using Modeling.Domain.Documents;

namespace Modeling.Application.Reporting;

/// <summary>
/// 定义多模型工程文档报表生成器契约（对应 Reporting 模块）。
/// </summary>
public interface IModelReportGenerator
{
    /// <summary>
    /// 按指定格式生成覆盖 CDM、LDM、PDM、BPM、OOM 及诊断汇总的完整模型设计说明书。
    /// </summary>
    /// <param name="document">源多模型文档。</param>
    /// <param name="format">输出格式（Markdown 或 HTML）。</param>
    /// <returns>生成的报表正文文本。</returns>
    string Generate(ModelDocument document, ReportFormat format);
}
