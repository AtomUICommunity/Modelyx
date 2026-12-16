using System.Net;
using System.Text;
using Modeling.Application.Contracts;

namespace Modeling.Application.Diff;

/// <summary>
/// 模型差异比较独立报表生成器，输出包含新增/修改/删除/待确认汇总及属性级差异树的 Markdown 与 HTML 比较报告。
/// </summary>
public sealed class ModelComparisonReportGenerator : IModelComparisonReportGenerator
{
    /// <summary>
    /// 初始化模型差异比较报表生成器实例。
    /// </summary>
    public ModelComparisonReportGenerator()
    {
    }

    /// <summary>
    /// 将模型差异比较结果生成结构化 Markdown 比较报告。
    /// </summary>
    /// <param name="targetModelName">当前目标模型名称。</param>
    /// <param name="diffResult">结构化差异结果。</param>
    /// <returns>Markdown 差异报告文本。</returns>
    public string GenerateMarkdown(string targetModelName, ModelDiffResult diffResult)
    {
        ArgumentNullException.ThrowIfNull(diffResult);

        int added = diffResult.Items.Count(i => i.ChangeKind == DiffChangeKind.Added);
        int modified = diffResult.Items.Count(i => i.ChangeKind == DiffChangeKind.Modified);
        int removed = diffResult.Items.Count(i => i.ChangeKind == DiffChangeKind.Removed);
        int pending = diffResult.Items.Count(i => i.ChangeKind == DiffChangeKind.PendingConfirmation);

        StringBuilder sb = new();
        sb.AppendLine($"# 模型差异比较报告：{targetModelName} ⇄ {diffResult.SourceTitle}");
        sb.AppendLine();
        sb.AppendLine($"- **匹配策略**：{diffResult.Strategy}");
        sb.AppendLine($"- **差异总计**：{diffResult.Items.Count} 项（新增 {added} / 修改 {modified} / 删除 {removed} / 待确认 {pending}）");
        sb.AppendLine();
        sb.AppendLine("## 对象差异清单");
        sb.AppendLine();
        sb.AppendLine("| 变更状态 | 对象类型 | 对象名称 | 差异摘要 |");
        sb.AppendLine("| --- | --- | --- | --- |");
        foreach (ModelDiffItem item in diffResult.Items)
        {
            sb.AppendLine($"| {FormatChangeKind(item.ChangeKind)} | {item.ObjectKind} | `{item.Title}` | {item.Summary} |");
        }

        List<ModelDiffItem> detailed = diffResult.Items.Where(i => i.PropertyChanges.Count > 0).ToList();
        if (detailed.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## 属性级变更明细");
            foreach (ModelDiffItem item in detailed)
            {
                sb.AppendLine();
                sb.AppendLine($"### {item.ObjectKind}：{item.Title}");
                sb.AppendLine();
                sb.AppendLine("| 属性路径 | 当前值 | 来源值 |");
                sb.AppendLine("| --- | --- | --- |");
                foreach (DiffPropertyChange prop in item.PropertyChanges)
                {
                    sb.AppendLine($"| `{prop.PropertyPath}` | {EscapeMd(prop.CurrentValue)} | {EscapeMd(prop.IncomingValue)} |");
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// 将模型差异比较结果生成可独立浏览与打印的 HTML 比较报告。
    /// </summary>
    /// <param name="targetModelName">当前目标模型名称。</param>
    /// <param name="diffResult">结构化差异结果。</param>
    /// <returns>完整 HTML 文档文本。</returns>
    public string GenerateHtml(string targetModelName, ModelDiffResult diffResult)
    {
        ArgumentNullException.ThrowIfNull(diffResult);

        int added = diffResult.Items.Count(i => i.ChangeKind == DiffChangeKind.Added);
        int modified = diffResult.Items.Count(i => i.ChangeKind == DiffChangeKind.Modified);
        int removed = diffResult.Items.Count(i => i.ChangeKind == DiffChangeKind.Removed);
        int pending = diffResult.Items.Count(i => i.ChangeKind == DiffChangeKind.PendingConfirmation);

        StringBuilder sb = new();
        sb.AppendLine("<!DOCTYPE html><html lang=\"zh-CN\"><head><meta charset=\"UTF-8\">");
        sb.AppendLine($"<title>模型差异比较报告 - {WebUtility.HtmlEncode(targetModelName)}</title>");
        sb.AppendLine("<style>body{font-family:'Segoe UI','Microsoft YaHei',sans-serif;margin:24px;color:#1f2937;}table{border-collapse:collapse;width:100%;margin:12px 0 24px;}th,td{border:1px solid #d1d5db;padding:8px 10px;text-align:left;font-size:13px;}th{background:#f3f4f6;}.badge{display:inline-block;padding:2px 8px;border-radius:10px;font-size:12px;font-weight:600;}.Added{background:#dcfce7;color:#166534;}.Modified{background:#dbeafe;color:#1d4ed8;}.Removed{background:#fee2e2;color:#991b1b;}.PendingConfirmation{background:#fef3c7;color:#92400e;}</style>");
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>模型差异比较报告：{WebUtility.HtmlEncode(targetModelName)} ⇄ {WebUtility.HtmlEncode(diffResult.SourceTitle)}</h1>");
        sb.AppendLine($"<p>匹配策略：<strong>{diffResult.Strategy}</strong> ｜ 差异总计：<strong>{diffResult.Items.Count}</strong>（新增 {added} / 修改 {modified} / 删除 {removed} / 待确认 {pending}）</p>");
        sb.AppendLine("<table><thead><tr><th>状态</th><th>对象类型</th><th>对象名称</th><th>差异摘要</th></tr></thead><tbody>");
        foreach (ModelDiffItem item in diffResult.Items)
        {
            sb.AppendLine($"<tr><td><span class=\"badge {item.ChangeKind}\">{WebUtility.HtmlEncode(FormatChangeKind(item.ChangeKind))}</span></td><td>{WebUtility.HtmlEncode(item.ObjectKind)}</td><td><code>{WebUtility.HtmlEncode(item.Title)}</code></td><td>{WebUtility.HtmlEncode(item.Summary)}</td></tr>");
        }

        sb.AppendLine("</tbody></table>");

        foreach (ModelDiffItem item in diffResult.Items.Where(i => i.PropertyChanges.Count > 0))
        {
            sb.AppendLine($"<h2>属性级差异：{WebUtility.HtmlEncode(item.Title)}</h2>");
            sb.AppendLine("<table><thead><tr><th>属性路径</th><th>当前值</th><th>来源值</th></tr></thead><tbody>");
            foreach (DiffPropertyChange prop in item.PropertyChanges)
            {
                sb.AppendLine($"<tr><td><code>{WebUtility.HtmlEncode(prop.PropertyPath)}</code></td><td>{WebUtility.HtmlEncode(prop.CurrentValue)}</td><td>{WebUtility.HtmlEncode(prop.IncomingValue)}</td></tr>");
            }

            sb.AppendLine("</tbody></table>");
        }

        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// 格式化差异变更状态的中文标签。
    /// </summary>
    /// <param name="kind">变更状态枚举。</param>
    /// <returns>中文标签。</returns>
    private static string FormatChangeKind(DiffChangeKind kind) => kind switch
    {
        DiffChangeKind.Added => "新增",
        DiffChangeKind.Modified => "修改",
        DiffChangeKind.Removed => "删除",
        DiffChangeKind.PendingConfirmation => "待确认",
        _ => kind.ToString()
    };

    /// <summary>
    /// 转义 Markdown 表格单元格中的管道符与换行符。
    /// </summary>
    /// <param name="text">原始文本。</param>
    /// <returns>安全单元格文本。</returns>
    private static string EscapeMd(string text) =>
        (text ?? string.Empty).Replace("|", "\\|", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
}
