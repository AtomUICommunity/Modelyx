using System.Text;
using System.Xml.Linq;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Glossary;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Interop;

/// <summary>
/// Excel 电子表格（多工作表 SpreadsheetML <c>.xls</c> XML 与标准 UTF-8 <c>.csv</c>）双向导入导出服务
/// </summary>
public sealed class ExcelSpreadsheetInteropService
{
    private static readonly XNamespace Ss = "urn:schemas-microsoft-com:office:spreadsheet";

    /// <summary>
    /// 初始化 Excel 双向互操作服务实例。
    /// </summary>
    public ExcelSpreadsheetInteropService()
    {
    }

    /// <summary>
    /// 将当前模型文档导出为多工作表 Microsoft Excel SpreadsheetML 工作簿（包含 Tables、Columns、ForeignKeys、Glossary 四个工作表）。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <returns>可直接由 Microsoft Excel / WPS 打开的多工作表 XML 文本。</returns>
    public string ExportToExcelWorkbookXml(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        XElement tablesSheet = BuildWorksheet("Tables",
            ["Schema", "TableCode", "TableName", "Package", "Tablespace", "Comment"],
            document.Tables.Select(t => new[] { t.Schema, t.Code, t.DisplayName, t.PackageName ?? "", t.Tablespace ?? "", t.Comment }));

        XElement columnsSheet = BuildWorksheet("Columns",
            ["Schema", "TableCode", "TableName", "ColumnCode", "ColumnName", "LogicalType", "Length", "Nullable", "IsPrimaryKey", "Comment"],
            document.Tables.SelectMany(t => t.Columns.Select(c => new[]
            {
                t.Schema, t.Code, t.DisplayName, c.Code, c.DisplayName, c.LogicalType.ToString(),
                c.Length?.ToString() ?? "", c.IsNullable ? "TRUE" : "FALSE", t.IsPrimaryKeyColumn(c.Id) ? "TRUE" : "FALSE", c.Comment
            })));

        XElement fksSheet = BuildWorksheet("ForeignKeys",
            ["ConstraintName", "ChildTable", "ParentTable", "UpdateAction", "DeleteAction", "Comment"],
            document.ForeignKeys.Select(fk => new[]
            {
                fk.ConstraintName,
                document.FindTable(fk.ChildTableId)?.GetQualifiedCode() ?? fk.ChildTableId,
                document.FindTable(fk.ParentTableId)?.GetQualifiedCode() ?? fk.ParentTableId,
                fk.UpdateAction.ToString(), fk.DeleteAction.ToString(), fk.Comment
            }));

        XElement glossarySheet = BuildWorksheet("Glossary",
            ["TermName", "StandardCode", "Category", "Description"],
            document.GlossaryTerms.Select(g => new[] { g.Name, g.StandardCode, g.Category, g.Definition }));

        XDocument workbook = new(
            new XDeclaration("1.0", "UTF-8", null),
            new XProcessingInstruction("mso-application", "progid=\"Excel.Sheet\""),
            new XElement(Ss + "Workbook",
                new XAttribute(XNamespace.Xmlns + "ss", Ss.NamespaceName),
                tablesSheet, columnsSheet, fksSheet, glossarySheet));

        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + workbook;
    }

    /// <summary>
    /// 将模型中的表与列导出为标准 RFC 4180 UTF-8 CSV 文本。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <returns>CSV 文本。</returns>
    public string ExportColumnsToCsv(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        StringBuilder sb = new();
        sb.AppendLine("Schema,TableCode,TableName,ColumnCode,ColumnName,LogicalType,Length,Nullable,IsPrimaryKey,Comment");
        foreach (Table table in document.Tables)
        {
            foreach (Column col in table.Columns)
            {
                sb.AppendLine(string.Join(",",
                    CsvCell(table.Schema),
                    CsvCell(table.Code),
                    CsvCell(table.DisplayName),
                    CsvCell(col.Code),
                    CsvCell(col.DisplayName),
                    CsvCell(col.LogicalType.ToString()),
                    CsvCell(col.Length?.ToString() ?? string.Empty),
                    CsvCell(col.IsNullable ? "TRUE" : "FALSE"),
                    CsvCell(table.IsPrimaryKeyColumn(col.Id) ? "TRUE" : "FALSE"),
                    CsvCell(col.Comment)));
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// 从 Excel SpreadsheetML XML（<c>.xls</c>）或 UTF-8 CSV 批量导入物理表、列与主键到目标模型文档。
    /// </summary>
    /// <param name="content">Excel XML 或 CSV 文本。</param>
    /// <param name="target">目标模型文档。</param>
    /// <returns>导入的表数量与列数量。</returns>
    public (int ImportedTables, int ImportedColumns) ImportIntoDocument(string content, ModelDocument target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (string.IsNullOrWhiteSpace(content)) return (0, 0);

        List<string[]> rows = content.TrimStart().StartsWith('<')
            ? ParseExcelColumnsWorksheet(content)
            : ParseCsvRows(content);

        if (rows.Count <= 1) return (0, 0);

        Dictionary<string, Table> tableByKey = target.Tables
            .ToDictionary(t => $"{t.Schema}\0{t.Code}", StringComparer.OrdinalIgnoreCase);

        int newTables = 0, newCols = 0;
        Diagram? er = target.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.PhysicalEr);

        for (int i = 1; i < rows.Count; i++)
        {
            string[] cols = rows[i];
            if (cols.Length < 6) continue;
            string schema = string.IsNullOrWhiteSpace(cols[0]) ? "dbo" : cols[0].Trim();
            string tableCode = cols[1].Trim();
            string tableName = string.IsNullOrWhiteSpace(cols[2]) ? tableCode : cols[2].Trim();
            string colCode = cols[3].Trim();
            string colName = string.IsNullOrWhiteSpace(cols[4]) ? colCode : cols[4].Trim();
            if (string.IsNullOrEmpty(tableCode) || string.IsNullOrEmpty(colCode)) continue;

            string key = $"{schema}\0{tableCode}";
            if (!tableByKey.TryGetValue(key, out Table? table))
            {
                table = new Table { Schema = schema, Code = tableCode, DisplayName = tableName };
                target.Tables.Add(table);
                tableByKey[key] = table;
                newTables++;
                if (er is not null)
                {
                    int idx = er.TableSymbols.Count;
                    er.TableSymbols.Add(new TableSymbol { TableId = table.Id, X = 60 + (idx % 4) * 280, Y = 60 + (idx / 4) * 200, Width = 220, Height = 128 });
                }
            }

            if (table.Columns.Any(c => string.Equals(c.Code, colCode, StringComparison.OrdinalIgnoreCase))) continue;

            Enum.TryParse(cols[5].Trim(), true, out LogicalDataType logicalType);
            int? len = cols.Length > 6 && int.TryParse(cols[6].Trim(), out int l) ? l : null;
            bool isPk = cols.Length > 8 && cols[8].Trim().Equals("TRUE", StringComparison.OrdinalIgnoreCase);
            bool nullable = !isPk && (cols.Length <= 7 || !cols[7].Trim().Equals("FALSE", StringComparison.OrdinalIgnoreCase));
            string comment = cols.Length > 9 ? cols[9].Trim() : string.Empty;

            Column column = new()
            {
                Code = colCode,
                DisplayName = colName,
                LogicalType = logicalType,
                Length = len,
                IsNullable = nullable,
                Comment = comment
            };
            table.Columns.Add(column);
            newCols++;

            if (isPk)
            {
                TableKey? pk = table.GetPrimaryKey();
                if (pk is null) table.Keys.Add(new TableKey { Name = $"PK_{table.Code}", IsPrimary = true, ColumnIds = [column.Id] });
                else if (!pk.ColumnIds.Contains(column.Id)) pk.ColumnIds.Add(column.Id);
            }
        }

        return (newTables, newCols);
    }

    /// <summary>构造单个 SpreadsheetML 工作表节点。</summary>
    private static XElement BuildWorksheet(string name, string[] headers, IEnumerable<string[]> rows)
    {
        XElement table = new(Ss + "Table");
        table.Add(BuildExcelRow(headers));
        foreach (string[] row in rows) table.Add(BuildExcelRow(row));
        return new XElement(Ss + "Worksheet", new XAttribute(Ss + "Name", name), table);
    }

    /// <summary>构造单行 Excel 单元格 XML。</summary>
    private static XElement BuildExcelRow(string[] values)
    {
        XElement row = new(Ss + "Row");
        foreach (string val in values)
        {
            row.Add(new XElement(Ss + "Cell", new XElement(Ss + "Data", new XAttribute(Ss + "Type", "String"), val ?? string.Empty)));
        }
        return row;
    }

    /// <summary>解析 Excel SpreadsheetML XML 中的 Columns 工作表。</summary>
    private static List<string[]> ParseExcelColumnsWorksheet(string xml)
    {
        XDocument doc = XDocument.Parse(xml);
        XElement? sheet = doc.Descendants(Ss + "Worksheet")
            .FirstOrDefault(w => string.Equals(w.Attribute(Ss + "Name")?.Value, "Columns", StringComparison.OrdinalIgnoreCase))
            ?? doc.Descendants(Ss + "Worksheet").FirstOrDefault();
        if (sheet is null) return [];

        return sheet.Descendants(Ss + "Row")
            .Select(r => r.Elements(Ss + "Cell").Select(c => c.Element(Ss + "Data")?.Value ?? string.Empty).ToArray())
            .ToList();
    }

    /// <summary>按 RFC 4180 解析带双引号转义的 CSV 行集。</summary>
    private static List<string[]> ParseCsvRows(string csv)
    {
        List<string[]> rows = [];
        foreach (string line in csv.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            List<string> fields = [];
            StringBuilder current = new();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                    else inQuotes = !inQuotes;
                }
                else if (ch == ',' && !inQuotes)
                {
                    fields.Add(current.ToString());
                    current.Clear();
                }
                else current.Append(ch);
            }
            fields.Add(current.ToString());
            rows.Add(fields.ToArray());
        }
        return rows;
    }

    /// <summary>转义单个 CSV 单元格。</summary>
    private static string CsvCell(string? text)
    {
        string val = text ?? string.Empty;
        return val.Contains(',') || val.Contains('"') || val.Contains('\n')
            ? "\"" + val.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : val;
    }
}
