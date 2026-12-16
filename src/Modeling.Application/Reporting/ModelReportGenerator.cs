using System.Net;
using System.Text;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;
using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;

namespace Modeling.Application.Reporting;

/// <summary>
/// 全模型设计说明书报表生成器，支持一键输出标准 Markdown 与自包含 Ant Design 风格 HTML 报告，
/// 覆盖 CDM、LDM、PDM（含视图/触发器/存储过程）、BPM 业务流程、OOM UML 类图及模型校验结果。
/// </summary>
public sealed class ModelReportGenerator : IModelReportGenerator
{
    private readonly IModelValidator _validator;

    /// <summary>
    /// 使用模型校验器初始化报表生成器。
    /// </summary>
    /// <param name="validator">模型校验器。</param>
    public ModelReportGenerator(IModelValidator validator)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    }

    /// <summary>
    /// 为当前多模型文档生成指定格式的完整设计报表。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <param name="format">导出格式。</param>
    /// <returns>报表文本。</returns>
    public string Generate(ModelDocument document, ReportFormat format)
    {
        ArgumentNullException.ThrowIfNull(document);
        return format switch
        {
            ReportFormat.Html => GenerateHtml(document),
            ReportFormat.Rtf => GenerateRtf(document),
            _ => GenerateMarkdown(document)
        };
    }

    /// <summary>
    /// 生成兼容 Microsoft Word / WPS 的标准 RTF 富文本设计说明书（自动对中文进行 Unicode <c>\uNNNN?</c> 编码）。
    /// </summary>
    /// <param name="doc">源模型文档。</param>
    /// <returns>标准 RTF 文本。</returns>
    private string GenerateRtf(ModelDocument doc)
    {
        string md = GenerateMarkdown(doc);
        StringBuilder sb = new();
        sb.AppendLine(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Microsoft YaHei;}{\f1 Consolas;}}");
        sb.AppendLine(@"\fs28\b " + EscapeRtf($"{doc.DisplayName} — 模型设计说明书") + @"\b0\fs20\par\par");

        foreach (string line in md.Split(['\r', '\n'], StringSplitOptions.None))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                sb.AppendLine(@"\par\fs24\b " + EscapeRtf(line[3..]) + @"\b0\fs20\par");
            }
            else if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                sb.AppendLine(@"\par\fs21\b " + EscapeRtf(line[4..]) + @"\b0\fs20\par");
            }
            else if (!line.StartsWith("# ", StringComparison.Ordinal))
            {
                sb.AppendLine(EscapeRtf(line) + @"\par");
            }
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>将任意 UTF-16 文本转义为标准 RTF 兼容字面量。</summary>
    /// <param name="text">原始文本。</param>
    /// <returns>RTF 安全字符串。</returns>
    internal static string EscapeRtf(string text)
    {
        StringBuilder sb = new();
        foreach (char ch in text)
        {
            if (ch is '\\' or '{' or '}')
            {
                sb.Append('\\').Append(ch);
            }
            else if (ch <= 127)
            {
                sb.Append(ch);
            }
            else
            {
                sb.Append(@"\u").Append(((short)ch).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('?');
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// 生成结构清晰的 Markdown 模型说明书。
    /// </summary>
    /// <param name="doc">模型文档。</param>
    /// <returns>Markdown 文本。</returns>
    private string GenerateMarkdown(ModelDocument doc)
    {
        IReadOnlyList<ModelDiagnostic> diagnostics = _validator.Validate(doc);
        StringBuilder sb = new();

        sb.AppendLine($"# {doc.DisplayName} — 数据与架构模型设计说明书");
        sb.AppendLine();
        sb.AppendLine($"- **文档标识**：`{doc.Id}`");
        sb.AppendLine($"- **目标方言**：`{doc.TargetDialect} ({doc.TargetDialectVersion})`");
        sb.AppendLine($"- **图纸数量**：{doc.Diagrams.Count} 张（{string.Join("、", doc.Diagrams.Select(d => d.Name))}）");
        sb.AppendLine($"- **模型资产统计**：CDM 实体 {doc.ConceptualEntities.Count} / 数据项 {doc.DataItems.Count} ｜ LDM 实体 {doc.LogicalEntities.Count} ｜ PDM 表 {doc.Tables.Count} / 视图 {doc.Views.Count} / 触发器 {doc.Triggers.Count} ｜ BPM 泳道 {doc.BpmLanes.Count} / 节点 {doc.BpmNodes.Count} ｜ OOM 分类器 {doc.OomClassifiers.Count}");
        sb.AppendLine();

        // 1. CDM
        if (doc.ConceptualEntities.Count > 0 || doc.DataItems.Count > 0)
        {
            sb.AppendLine("## 1. 概念数据模型 (CDM)");
            sb.AppendLine();
            sb.AppendLine("### 概念实体清单");
            sb.AppendLine("| 显示名 | 编码 | 属性数 | 说明 |");
            sb.AppendLine("| --- | --- | --- | --- |");
            foreach (ConceptualEntity e in doc.ConceptualEntities)
            {
                sb.AppendLine($"| {e.DisplayName} | `{e.Code}` | {e.Attributes.Count} | {e.Comment} |");
            }

            if (doc.ConceptualRelationships.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("### 概念关系（含 M:N 多对多）");
                sb.AppendLine("| 关系名 | 实体一 | 实体二 | 基数 | 类型 |");
                sb.AppendLine("| --- | --- | --- | --- | --- |");
                foreach (ConceptualRelationship r in doc.ConceptualRelationships)
                {
                    string e1 = doc.FindConceptualEntity(r.EntityOneId)?.DisplayName ?? r.EntityOneId;
                    string e2 = doc.FindConceptualEntity(r.EntityTwoId)?.DisplayName ?? r.EntityTwoId;
                    sb.AppendLine($"| {r.DisplayName} | {e1} | {e2} | {r.OneToTwoCardinality} / {r.TwoToOneCardinality} | {(r.IsManyToMany ? "M:N 多对多" : "标准关系")} |");
                }
            }

            sb.AppendLine();
        }

        // 2. LDM
        if (doc.LogicalEntities.Count > 0)
        {
            sb.AppendLine("## 2. 逻辑数据模型 (LDM)");
            sb.AppendLine();
            sb.AppendLine("| 逻辑实体 | 编码 | 属性数 | 标识符数 | 溯源 |");
            sb.AppendLine("| --- | --- | --- | --- | --- |");
            foreach (LogicalEntity le in doc.LogicalEntities)
            {
                sb.AppendLine($"| {le.DisplayName} | `{le.Code}` | {le.Attributes.Count} | {le.Identifiers.Count} | {le.SourceObjectId ?? "-"} |");
            }

            sb.AppendLine();
        }

        // 3. PDM
        if (doc.Tables.Count > 0)
        {
            sb.AppendLine("## 3. 物理数据模型 (PDM)");
            sb.AppendLine();
            foreach (Table t in doc.Tables)
            {
                sb.AppendLine($"### 表：{t.DisplayName} (`{t.GetQualifiedCode()}`)");
                if (!string.IsNullOrWhiteSpace(t.Comment))
                {
                    sb.AppendLine($"> {t.Comment}");
                }

                sb.AppendLine();
                sb.AppendLine("| 列编码 | 显示名 | 类型 | 可空 | 主键 | 自增 | 注释 |");
                sb.AppendLine("| --- | --- | --- | --- | --- | --- | --- |");
                foreach (Column col in t.Columns)
                {
                    sb.AppendLine($"| `{col.Code}` | {col.DisplayName} | `{col.LogicalType}` | {(col.IsNullable ? "NULL" : "NOT NULL")} | {(t.IsPrimaryKeyColumn(col.Id) ? "PK" : "")} | {(col.IsIdentity ? "是" : "")} | {col.Comment} |");
                }

                sb.AppendLine();
            }

            if (doc.Views.Count > 0)
            {
                sb.AppendLine("### 数据库视图 (Views)");
                foreach (DatabaseView v in doc.Views)
                {
                    sb.AppendLine($"- **{v.DisplayName}** (`{v.GetQualifiedCode()}`): `{v.SqlQuery.Replace('\n', ' ').Trim()}`");
                }

                sb.AppendLine();
            }

            if (doc.Triggers.Count > 0)
            {
                sb.AppendLine("### 触发器 (Triggers)");
                foreach (DatabaseTrigger tr in doc.Triggers)
                {
                    string tblName = doc.FindTable(tr.TableId)?.GetQualifiedCode() ?? tr.TableId;
                    sb.AppendLine($"- `{tr.Name}` ({tr.Timing} {tr.Event} ON `{tblName}`)");
                }

                sb.AppendLine();
            }
        }

        // 4. BPM
        if (doc.BpmNodes.Count > 0)
        {
            sb.AppendLine("## 4. 业务流程模型 (BPM)");
            sb.AppendLine();
            sb.AppendLine("| 节点名称 | 类型 | 所属泳道 | 责任角色 | 说明 |");
            sb.AppendLine("| --- | --- | --- | --- | --- |");
            foreach (BpmNode node in doc.BpmNodes)
            {
                string laneName = doc.BpmLanes.FirstOrDefault(l => string.Equals(l.Id, node.LaneId, StringComparison.Ordinal))?.Name ?? "-";
                sb.AppendLine($"| {node.Name} | `{node.Kind}` | {laneName} | {node.Performer} | {node.Description} |");
            }

            sb.AppendLine();
        }

        // 5. OOM
        if (doc.OomClassifiers.Count > 0)
        {
            sb.AppendLine("## 5. 面向对象模型 (OOM / UML)");
            sb.AppendLine();
            sb.AppendLine("| 类型 | 名称 | 命名空间 | 属性数 | 方法数 | 注释 |");
            sb.AppendLine("| --- | --- | --- | --- | --- | --- |");
            foreach (OomClassifier cls in doc.OomClassifiers)
            {
                sb.AppendLine($"| `{cls.Kind}` | `{cls.Name}` | `{cls.Namespace}` | {cls.Attributes.Count} | {cls.Operations.Count} | {cls.Comment} |");
            }

            sb.AppendLine();
        }

        // 6. 校验诊断
        sb.AppendLine("## 6. 模型校验诊断摘要");
        sb.AppendLine();
        if (diagnostics.Count == 0)
        {
            sb.AppendLine("✅ 当前全模型校验通过，无错误或警告。");
        }
        else
        {
            sb.AppendLine("| 级别 | 编码 | 位置 | 说明 |");
            sb.AppendLine("| --- | --- | --- | --- |");
            foreach (ModelDiagnostic diag in diagnostics)
            {
                sb.AppendLine($"| {diag.Severity} | `{diag.Code}` | {diag.Location ?? "-"} | {diag.Message} |");
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// 生成带现代 Ant Design 排版的自包含 HTML 报表文档，可在任意浏览器打开或直接打印成 PDF。
    /// </summary>
    /// <param name="doc">模型文档。</param>
    /// <returns>完整 HTML 文本。</returns>
    private string GenerateHtml(ModelDocument doc)
    {
        IReadOnlyList<ModelDiagnostic> diagnostics = _validator.Validate(doc);
        StringBuilder sb = new();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"zh-CN\"><head><meta charset=\"utf-8\"/>");
        sb.AppendLine($"<title>{Encode(doc.DisplayName)} - 模型设计说明书</title>");
        sb.AppendLine("<style>body{font-family:-apple-system,BlinkMacSystemFont,'Segoe UI','PingFang SC',sans-serif;max-width:1100px;margin:28px auto;padding:0 24px;color:#1f2937;line-height:1.6}h1{color:#1677ff;border-bottom:2px solid #e6f4ff;padding-bottom:8px}h2{margin-top:28px;color:#111827}table{width:100%;border-collapse:collapse;margin:12px 0;font-size:13px}th,td{border:1px solid #e5e7eb;padding:8px 10px;text-align:left}th{background:#f8fafc;font-weight:600}.badge{display:inline-block;padding:2px 8px;border-radius:4px;font-size:12px;background:#e6f4ff;color:#1677ff;margin-right:6px}code{background:#f3f4f6;padding:1px 5px;border-radius:3px}</style>");
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>{Encode(doc.DisplayName)} — 全模型设计说明书</h1>");
        sb.AppendLine($"<p><span class=\"badge\">方言: {doc.TargetDialect}</span><span class=\"badge\">CDM 实体: {doc.ConceptualEntities.Count}</span><span class=\"badge\">LDM 实体: {doc.LogicalEntities.Count}</span><span class=\"badge\">PDM 表: {doc.Tables.Count}</span><span class=\"badge\">BPM 节点: {doc.BpmNodes.Count}</span><span class=\"badge\">OOM 类: {doc.OomClassifiers.Count}</span></p>");

        if (doc.ConceptualEntities.Count > 0)
        {
            sb.AppendLine("<h2>1. 概念数据模型 (CDM)</h2><table><thead><tr><th>显示名</th><th>编码</th><th>属性数</th><th>说明</th></tr></thead><tbody>");
            foreach (ConceptualEntity e in doc.ConceptualEntities)
            {
                sb.AppendLine($"<tr><td>{Encode(e.DisplayName)}</td><td><code>{Encode(e.Code)}</code></td><td>{e.Attributes.Count}</td><td>{Encode(e.Comment)}</td></tr>");
            }

            sb.AppendLine("</tbody></table>");
        }

        if (doc.Tables.Count > 0)
        {
            sb.AppendLine("<h2>2. 物理数据模型 (PDM)</h2>");
            foreach (Table t in doc.Tables)
            {
                sb.AppendLine($"<h3>{Encode(t.DisplayName)} (<code>{Encode(t.GetQualifiedCode())}</code>)</h3>");
                sb.AppendLine("<table><thead><tr><th>列编码</th><th>显示名</th><th>类型</th><th>可空</th><th>主键</th><th>注释</th></tr></thead><tbody>");
                foreach (Column col in t.Columns)
                {
                    sb.AppendLine($"<tr><td><code>{Encode(col.Code)}</code></td><td>{Encode(col.DisplayName)}</td><td><code>{col.LogicalType}</code></td><td>{(col.IsNullable ? "NULL" : "NOT NULL")}</td><td>{(t.IsPrimaryKeyColumn(col.Id) ? "PK" : "")}</td><td>{Encode(col.Comment)}</td></tr>");
                }

                sb.AppendLine("</tbody></table>");
            }
        }

        if (doc.BpmNodes.Count > 0)
        {
            sb.AppendLine("<h2>3. 业务流程模型 (BPM)</h2><table><thead><tr><th>节点</th><th>类型</th><th>泳道</th><th>角色</th><th>说明</th></tr></thead><tbody>");
            foreach (BpmNode node in doc.BpmNodes)
            {
                string lane = doc.BpmLanes.FirstOrDefault(l => string.Equals(l.Id, node.LaneId, StringComparison.Ordinal))?.Name ?? "-";
                sb.AppendLine($"<tr><td>{Encode(node.Name)}</td><td><code>{node.Kind}</code></td><td>{Encode(lane)}</td><td>{Encode(node.Performer)}</td><td>{Encode(node.Description)}</td></tr>");
            }

            sb.AppendLine("</tbody></table>");
        }

        if (doc.OomClassifiers.Count > 0)
        {
            sb.AppendLine("<h2>4. 面向对象模型 (OOM / UML)</h2><table><thead><tr><th>类型</th><th>类名</th><th>命名空间</th><th>属性</th><th>方法</th></tr></thead><tbody>");
            foreach (OomClassifier cls in doc.OomClassifiers)
            {
                sb.AppendLine($"<tr><td><code>{cls.Kind}</code></td><td><code>{Encode(cls.Name)}</code></td><td><code>{Encode(cls.Namespace)}</code></td><td>{cls.Attributes.Count}</td><td>{cls.Operations.Count}</td></tr>");
            }

            sb.AppendLine("</tbody></table>");
        }

        sb.AppendLine("<h2>5. 模型校验诊断</h2><table><thead><tr><th>级别</th><th>编码</th><th>位置</th><th>说明</th></tr></thead><tbody>");
        foreach (ModelDiagnostic diag in diagnostics)
        {
            sb.AppendLine($"<tr><td>{diag.Severity}</td><td><code>{Encode(diag.Code)}</code></td><td>{Encode(diag.Location ?? "-")}</td><td>{Encode(diag.Message)}</td></tr>");
        }

        sb.AppendLine("</tbody></table></body></html>");
        return sb.ToString();
    }

    /// <summary>
    /// 对 HTML 输出内容执行安全实体转义。
    /// </summary>
    /// <param name="text">原始文本。</param>
    /// <returns>HTML 转义文本。</returns>
    private static string Encode(string text)
    {
        return WebUtility.HtmlEncode(text ?? string.Empty);
    }
}
