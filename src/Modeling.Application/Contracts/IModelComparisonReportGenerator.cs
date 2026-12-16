using Modeling.Application.Diff;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义模型差异比较独立报表（Markdown 与 HTML 格式）生成器契约。
/// </summary>
public interface IModelComparisonReportGenerator
{
    /// <summary>
    /// 将模型差异比较结果生成结构化 Markdown 比较报告（含汇总统计与属性级变更明细）。
    /// </summary>
    /// <param name="targetModelName">当前目标模型名称。</param>
    /// <param name="diffResult">结构化差异结果。</param>
    /// <returns>Markdown 格式差异报告文本。</returns>
    string GenerateMarkdown(string targetModelName, ModelDiffResult diffResult);

    /// <summary>
    /// 将模型差异比较结果生成可独立浏览与打印的 HTML 比较报告。
    /// </summary>
    /// <param name="targetModelName">当前目标模型名称。</param>
    /// <param name="diffResult">结构化差异结果。</param>
    /// <returns>完整 HTML 文档文本。</returns>
    string GenerateHtml(string targetModelName, ModelDiffResult diffResult);
}
