using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Modeling.Domain.Documents;
using Modeling.Domain.Glossary;
using Modeling.Domain.Physical;
using Modeling.Domain.Reporting;
using Modeling.Domain.Requirements;

namespace Modeling.Application.Reporting;

/// <summary>
/// 原生 Microsoft Word（<c>.docx</c> / OpenXML OOXML）文档报表生成器，零外部依赖构建标准 ZIP OpenXML 包，支持按 <see cref="ReportTemplateDefinition"/> 编排章节。
/// </summary>
public sealed class DocxReportGenerator
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// 初始化 Word <c>.docx</c> 报表生成器实例。
    /// </summary>
    public DocxReportGenerator()
    {
    }

    /// <summary>
    /// 根据指定模型文档与报表模板生成合法的原生 <c>.docx</c> 二进制字节流，可直接由 Word / WPS / LibreOffice 打开。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <param name="template">可选报表模板定义（为空时使用默认全章节模板）。</param>
    /// <returns>完整的 <c>.docx</c> 文件字节数组。</returns>
    public byte[] GenerateDocxBytes(ModelDocument document, ReportTemplateDefinition? template = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ReportTemplateDefinition cfg = template ?? new ReportTemplateDefinition();

        XElement body = new(W + "body");
        body.Add(Heading($"{cfg.Title} — {document.DisplayName}", 32));
        body.Add(Paragraph($"编制：{cfg.Author} ｜ 方言：{document.TargetDialect} {document.TargetDialectVersion} ｜ 模型类型：{document.Kind}"));

        foreach (string section in cfg.SectionOrder)
        {
            switch (section)
            {
                case "Overview" when cfg.IncludeOverview:
                    body.Add(Heading("1. 模型总体概览", 26));
                    body.Add(BuildTable(
                        ["指标项", "数量"],
                        [
                            ["物理表 (Tables)", document.Tables.Count.ToString()],
                            ["外键引用 (ForeignKeys)", document.ForeignKeys.Count.ToString()],
                            ["视图 / 触发器 / 存储过程", $"{document.Views.Count} / {document.Triggers.Count} / {document.StoredProcedures.Count}"],
                            ["同义词 / 权限 / 多维立方体", $"{document.Synonyms.Count} / {document.Grants.Count} / {document.Cubes.Count}"],
                            ["图纸总数 (Diagrams)", document.Diagrams.Count.ToString()]
                        ]));
                    break;

                case "Tables" when cfg.IncludeTables && document.Tables.Count > 0:
                    body.Add(Heading("2. 数据字典与表结构明细", 26));
                    foreach (Table table in document.Tables)
                    {
                        body.Add(Heading($"{table.DisplayName} ({table.GetQualifiedCode()})", 22));
                        if (!string.IsNullOrWhiteSpace(table.Comment))
                        {
                            body.Add(Paragraph($"说明：{table.Comment}"));
                        }

                        List<string[]> rows = table.Columns.Select(c => new[]
                        {
                            c.Code,
                            c.DisplayName,
                            c.DialectTypeOverride ?? (c.Length.HasValue ? $"{c.LogicalType}({c.Length})" : c.LogicalType.ToString()),
                            table.IsPrimaryKeyColumn(c.Id) ? "PK" : (c.IsNullable ? "NULL" : "NOT NULL"),
                            c.Comment
                        }).ToList();
                        body.Add(BuildTable(["列代码", "中文名称", "数据类型", "约束", "注释"], rows));
                    }
                    break;

                case "ForeignKeys" when cfg.IncludeForeignKeys && document.ForeignKeys.Count > 0:
                    body.Add(Heading("3. 外键引用关系清单", 26));
                    List<string[]> fkRows = document.ForeignKeys.Select(fk => new[]
                    {
                        fk.ConstraintName,
                        document.FindTable(fk.ChildTableId)?.GetQualifiedCode() ?? fk.ChildTableId,
                        document.FindTable(fk.ParentTableId)?.GetQualifiedCode() ?? fk.ParentTableId,
                        $"ON UPDATE {fk.UpdateAction} / ON DELETE {fk.DeleteAction}"
                    }).ToList();
                    body.Add(BuildTable(["约束名", "子表", "父表", "引用完整性规则"], fkRows));
                    break;

                case "Programmability" when cfg.IncludeProgrammability && (document.Views.Count + document.Triggers.Count + document.Synonyms.Count + document.Grants.Count > 0):
                    body.Add(Heading("4. 视图、触发器、同义词与权限", 26));
                    List<string[]> progRows = [];
                    foreach (DatabaseView v in document.Views) progRows.Add(["视图", v.GetQualifiedCode(), v.SqlQuery]);
                    foreach (DatabaseTrigger tr in document.Triggers) progRows.Add(["触发器", tr.Name, $"{tr.Timing} {tr.Event}"]);
                    foreach (DatabaseSynonym s in document.Synonyms) progRows.Add(["同义词", s.Name, $"FOR {s.TargetObjectName}"]);
                    foreach (DatabaseGrant g in document.Grants) progRows.Add(["权限授予", g.PrincipalName, $"{g.Privileges} ON {g.TargetObjectName}"]);
                    body.Add(BuildTable(["类型", "对象名", "定义摘要"], progRows));
                    break;

                case "Cubes" when cfg.IncludeCubes && document.Cubes.Count > 0:
                    body.Add(Heading("5. 多维星型/雪花模型立方体", 26));
                    List<string[]> cubeRows = document.Cubes.Select(c => new[]
                    {
                        c.Code,
                        c.Name,
                        document.FindTable(c.FactTableId)?.GetQualifiedCode() ?? c.FactTableId,
                        string.Join(", ", c.Measures)
                    }).ToList();
                    body.Add(BuildTable(["立方体代码", "名称", "中心事实表", "度量指标"], cubeRows));
                    break;

                case "Glossary" when cfg.IncludeGlossary && document.GlossaryTerms.Count > 0:
                    body.Add(Heading("6. 企业业务词汇表 (GLM)", 26));
                    List<string[]> glmRows = document.GlossaryTerms.Select(g => new[] { g.Name, g.StandardCode, g.Category, g.Definition }).ToList();
                    body.Add(BuildTable(["术语", "标准编码", "分类", "定义说明"], glmRows));
                    break;

                case "Requirements" when cfg.IncludeRequirements && document.Requirements.Count > 0:
                    body.Add(Heading("7. 需求追溯矩阵 (RQM)", 26));
                    List<string[]> rqmRows = document.Requirements.Select(r => new[] { r.Code, r.Title, r.Priority, r.Status }).ToList();
                    body.Add(BuildTable(["需求编号", "需求标题", "优先级", "状态"], rqmRows));
                    break;
            }
        }

        body.Add(Paragraph(cfg.FooterText));

        XDocument docXml = new(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W.NamespaceName), body));

        using MemoryStream ms = new();
        using (ZipArchive zip = new(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteZipEntry(zip, "[Content_Types].xml",
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                </Types>
                """);
            WriteZipEntry(zip, "_rels/.rels",
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                </Relationships>
                """);
            WriteZipEntry(zip, "word/_rels/document.xml.rels",
                """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"/>
                """);
            WriteZipEntry(zip, "word/document.xml", docXml.ToString(SaveOptions.DisableFormatting));
        }

        return ms.ToArray();
    }

    /// <summary>创建加粗标题段落。</summary>
    private static XElement Heading(string text, int halfPoints) =>
        new(W + "p",
            new XElement(W + "r",
                new XElement(W + "rPr", new XElement(W + "b"), new XElement(W + "sz", new XAttribute(W + "val", halfPoints))),
                new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));

    /// <summary>创建正文段落。</summary>
    private static XElement Paragraph(string text) =>
        new(W + "p",
            new XElement(W + "r",
                new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text ?? string.Empty)));

    /// <summary>创建带网格边框的 Word 表格元素。</summary>
    private static XElement BuildTable(string[] headers, IEnumerable<string[]> rows)
    {
        XElement tbl = new(W + "tbl",
            new XElement(W + "tblPr",
                new XElement(W + "tblBorders",
                    Border("top"), Border("left"), Border("bottom"), Border("right"), Border("insideH"), Border("insideV"))));

        tbl.Add(BuildRow(headers, isHeader: true));
        foreach (string[] row in rows)
        {
            tbl.Add(BuildRow(row, isHeader: false));
        }
        return tbl;
    }

    /// <summary>创建单个 Word 表格行。</summary>
    private static XElement BuildRow(string[] cells, bool isHeader)
    {
        XElement tr = new(W + "tr");
        foreach (string cell in cells)
        {
            XElement run = isHeader
                ? new XElement(W + "r", new XElement(W + "rPr", new XElement(W + "b")), new XElement(W + "t", cell ?? string.Empty))
                : new XElement(W + "r", new XElement(W + "t", cell ?? string.Empty));
            tr.Add(new XElement(W + "tc", new XElement(W + "p", run)));
        }
        return tr;
    }

    /// <summary>创建单元格单线边框定义。</summary>
    private static XElement Border(string side) =>
        new(W + side, new XAttribute(W + "val", "single"), new XAttribute(W + "sz", "4"), new XAttribute(W + "color", "CBD5E1"));

    /// <summary>以 UTF-8 写入 ZIP 条目。</summary>
    private static void WriteZipEntry(ZipArchive zip, string path, string content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }
}
