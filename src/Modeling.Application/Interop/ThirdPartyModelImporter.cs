using System.Text.RegularExpressions;
using System.Xml.Linq;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Interop;

/// <summary>
/// 第三方建模工具格式导入器，支持解析 第三方 XML（<c>.erwin</c> / <c>.xml</c>）与开源 DBML（<c>.dbml</c>）数据模型并自动生成物理 ER 图。
/// </summary>
public sealed partial class ThirdPartyModelImporter
{
    /// <summary>
    /// 初始化第三方建模格式导入器实例。
    /// </summary>
    public ThirdPartyModelImporter()
    {
    }

    /// <summary>
    /// 解析 第三方 XML 格式文件（包含 <c>Entity</c>、<c>Attribute</c> 与 <c>Relationship</c>）并转换为内部 PDM 模型文档。
    /// </summary>
    /// <param name="entityXml">外部 XML 源文本。</param>
    /// <param name="sourceName">来源文件名。</param>
    /// <returns>转换后的物理数据模型文档。</returns>
    public ModelDocument ImportEntityXml(string entityXml, string sourceName = "Imported.erwin")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityXml);

        XDocument xml = XDocument.Parse(entityXml);
        ModelDocument doc = new()
        {
            DisplayName = Path.GetFileNameWithoutExtension(sourceName),
            Kind = ModelKind.Physical,
            TargetDialect = DatabaseDialectKind.SqlServer
        };

        Dictionary<string, Table> tableById = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement entity in xml.Descendants().Where(e => e.Name.LocalName.Equals("Entity", StringComparison.OrdinalIgnoreCase)))
        {
            string id = entity.Attribute("id")?.Value ?? entity.Attribute("Id")?.Value ?? Guid.NewGuid().ToString("N");
            string name = entity.Attribute("Name")?.Value ?? ChildText(entity, "Name") ?? id;
            string code = ChildText(entity, "Physical_Name") ?? ChildText(entity, "Code") ?? name;
            Table table = new()
            {
                Id = id,
                Schema = "dbo",
                DisplayName = name,
                Code = code,
                Comment = ChildText(entity, "Definition") ?? ChildText(entity, "Comment") ?? string.Empty
            };

            List<string> pkIds = [];
            foreach (XElement attr in entity.Descendants().Where(a => a.Name.LocalName.Equals("Attribute", StringComparison.OrdinalIgnoreCase)))
            {
                string colName = attr.Attribute("Name")?.Value ?? ChildText(attr, "Name") ?? "Col";
                string colCode = ChildText(attr, "Physical_Name") ?? ChildText(attr, "Code") ?? colName;
                string rawType = ChildText(attr, "Physical_Data_Type") ?? ChildText(attr, "DataType") ?? "VARCHAR(100)";
                bool isPk = string.Equals(ChildText(attr, "Is_PK") ?? attr.Attribute("IsPrimaryKey")?.Value, "true", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(ChildText(attr, "Type"), "0", StringComparison.OrdinalIgnoreCase);
                bool nullable = !isPk && !string.Equals(ChildText(attr, "Null_Option_Type"), "NOT NULL", StringComparison.OrdinalIgnoreCase);

                (LogicalDataType logicalType, int? len) = ParseSqlType(rawType);
                Column col = new()
                {
                    Code = colCode,
                    DisplayName = colName,
                    LogicalType = logicalType,
                    Length = len,
                    IsNullable = nullable,
                    Comment = ChildText(attr, "Definition") ?? string.Empty
                };
                table.Columns.Add(col);
                if (isPk) pkIds.Add(col.Id);
            }

            if (pkIds.Count > 0)
            {
                table.Keys.Add(new TableKey { Name = $"PK_{table.Code}", IsPrimary = true, ColumnIds = pkIds });
            }

            doc.Tables.Add(table);
            tableById[id] = table;
            tableById[code] = table;
        }

        // 解析 外部 XML Relationship
        foreach (XElement rel in xml.Descendants().Where(r => r.Name.LocalName.Equals("Relationship", StringComparison.OrdinalIgnoreCase)))
        {
            string relName = rel.Attribute("Name")?.Value ?? ChildText(rel, "Name") ?? $"FK_{doc.ForeignKeys.Count + 1}";
            string? parentRef = rel.Attribute("ParentEntity")?.Value ?? ChildText(rel, "Parent_Entity_Ref");
            string? childRef = rel.Attribute("ChildEntity")?.Value ?? ChildText(rel, "Child_Entity_Ref");
            if (parentRef is null || childRef is null || !tableById.TryGetValue(parentRef, out Table? parent) || !tableById.TryGetValue(childRef, out Table? child))
                continue;

            TableKey? pk = parent.GetPrimaryKey();
            Column? parentCol = pk is not null ? parent.FindColumn(pk.ColumnIds[0]) : parent.Columns.FirstOrDefault();
            if (parentCol is null) continue;
            Column? childCol = child.Columns.FirstOrDefault(c => string.Equals(c.Code, parentCol.Code, StringComparison.OrdinalIgnoreCase));
            if (childCol is null)
            {
                childCol = new Column { Code = parentCol.Code, DisplayName = parentCol.DisplayName, LogicalType = parentCol.LogicalType, Length = parentCol.Length, IsNullable = true };
                child.Columns.Add(childCol);
            }

            doc.ForeignKeys.Add(new ForeignKey
            {
                ConstraintName = relName,
                DisplayName = relName,
                ParentTableId = parent.Id,
                ChildTableId = child.Id,
                TargetKeyId = pk?.Id ?? string.Empty,
                ColumnPairs = [new ForeignKeyColumnPair { ParentColumnId = parentCol.Id, ChildColumnId = childCol.Id }]
            });
        }

        BuildAutoPhysicalDiagram(doc);
        return doc;
    }

    /// <summary>
    /// 解析标准 DBML（Database Markup Language，<c>.dbml</c>）文本并生成物理数据模型与 ER 图。
    /// </summary>
    /// <param name="dbml">DBML 文本。</param>
    /// <param name="sourceName">来源文件名。</param>
    /// <returns>解析生成的物理数据模型文档。</returns>
    public ModelDocument ImportDbml(string dbml, string sourceName = "Imported.dbml")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dbml);

        ModelDocument doc = new()
        {
            DisplayName = Path.GetFileNameWithoutExtension(sourceName),
            Kind = ModelKind.Physical,
            TargetDialect = DatabaseDialectKind.PostgreSql
        };

        Dictionary<string, Table> tableMap = new(StringComparer.OrdinalIgnoreCase);
        List<(string ChildTable, string ChildCol, string ParentTable, string ParentCol)> inlineRefs = [];

        foreach (Match tm in DbmlTableRegex().Matches(dbml))
        {
            string rawName = tm.Groups["name"].Value.Trim('"', '`');
            string[] parts = rawName.Split('.');
            string schema = parts.Length > 1 ? parts[0] : "public";
            string code = parts[^1];
            Table table = new() { Schema = schema, Code = code, DisplayName = code };
            List<string> pkIds = [];

            foreach (string rawLine in tm.Groups["body"].Value.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("Note", StringComparison.OrdinalIgnoreCase) || line.StartsWith("indexes", StringComparison.OrdinalIgnoreCase))
                    continue;
                Match cm = DbmlColumnRegex().Match(line);
                if (!cm.Success) continue;

                string colCode = cm.Groups["col"].Value.Trim('"', '`');
                string typeSpec = cm.Groups["type"].Value.Trim();
                string settings = cm.Groups["settings"].Value;
                bool isPk = settings.Contains("pk", StringComparison.OrdinalIgnoreCase) || settings.Contains("primary key", StringComparison.OrdinalIgnoreCase);
                bool notNull = isPk || settings.Contains("not null", StringComparison.OrdinalIgnoreCase);
                bool isIdentity = settings.Contains("increment", StringComparison.OrdinalIgnoreCase);
                (LogicalDataType logicalType, int? len) = ParseSqlType(typeSpec);

                Column col = new()
                {
                    Code = colCode,
                    DisplayName = colCode,
                    LogicalType = logicalType,
                    Length = len,
                    IsNullable = !notNull,
                    IsIdentity = isIdentity
                };
                table.Columns.Add(col);
                if (isPk) pkIds.Add(col.Id);

                Match inlineRef = DbmlInlineRefRegex().Match(settings);
                if (inlineRef.Success)
                {
                    inlineRefs.Add((code, colCode, inlineRef.Groups["pt"].Value.Trim('"', '`'), inlineRef.Groups["pc"].Value.Trim('"', '`')));
                }
            }

            if (pkIds.Count > 0)
            {
                table.Keys.Add(new TableKey { Name = $"PK_{table.Code}", IsPrimary = true, ColumnIds = pkIds });
            }

            doc.Tables.Add(table);
            tableMap[code] = table;
            tableMap[$"{schema}.{code}"] = table;
        }

        // 解析独立 Ref: child.col > parent.col 语句
        foreach (Match rm in DbmlStandaloneRefRegex().Matches(dbml))
        {
            inlineRefs.Add((rm.Groups["ct"].Value.Trim('"', '`'), rm.Groups["cc"].Value.Trim('"', '`'),
                rm.Groups["pt"].Value.Trim('"', '`'), rm.Groups["pc"].Value.Trim('"', '`')));
        }

        foreach (var (ct, cc, pt, pc) in inlineRefs)
        {
            if (!tableMap.TryGetValue(ct, out Table? child) || !tableMap.TryGetValue(pt, out Table? parent)) continue;
            Column? childCol = child.Columns.FirstOrDefault(c => string.Equals(c.Code, cc, StringComparison.OrdinalIgnoreCase));
            Column? parentCol = parent.Columns.FirstOrDefault(c => string.Equals(c.Code, pc, StringComparison.OrdinalIgnoreCase));
            if (childCol is null || parentCol is null) continue;

            TableKey? pk = parent.GetPrimaryKey();
            doc.ForeignKeys.Add(new ForeignKey
            {
                ConstraintName = $"FK_{child.Code}_{parent.Code}_{childCol.Code}",
                DisplayName = $"{child.Code} -> {parent.Code}",
                ParentTableId = parent.Id,
                ChildTableId = child.Id,
                TargetKeyId = pk?.Id ?? string.Empty,
                ColumnPairs = [new ForeignKeyColumnPair { ParentColumnId = parentCol.Id, ChildColumnId = childCol.Id }]
            });
        }

        BuildAutoPhysicalDiagram(doc);
        return doc;
    }

    /// <summary>为导入的物理表与外键自动布局一张物理 ER 图纸。</summary>
    private static void BuildAutoPhysicalDiagram(ModelDocument doc)
    {
        Diagram diagram = new() { Name = $"{doc.DisplayName} - 物理图", Kind = DiagramKind.PhysicalEr };
        Dictionary<string, string> symMap = new(StringComparer.Ordinal);
        for (int i = 0; i < doc.Tables.Count; i++)
        {
            Table t = doc.Tables[i];
            TableSymbol sym = new()
            {
                TableId = t.Id,
                X = 60 + (i % 4) * 290,
                Y = 60 + (i / 4) * 220,
                Width = 230,
                Height = Math.Max(110, 52 + t.Columns.Count * 22)
            };
            diagram.TableSymbols.Add(sym);
            symMap[t.Id] = sym.Id;
        }

        foreach (ForeignKey fk in doc.ForeignKeys)
        {
            if (symMap.TryGetValue(fk.ChildTableId, out string? src) && symMap.TryGetValue(fk.ParentTableId, out string? dst))
            {
                diagram.ForeignKeySymbols.Add(new ForeignKeySymbol
                {
                    ForeignKeyId = fk.Id,
                    SourceTableSymbolId = src,
                    TargetTableSymbolId = dst,
                    ShowLabel = true
                });
            }
        }

        doc.Diagrams.Add(diagram);
        doc.DefaultDiagramId = diagram.Id;
    }

    /// <summary>按局部名称读取子元素文本。</summary>
    private static string? ChildText(XElement parent, string localName) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase))?.Value;

    /// <summary>解析常见 SQL/DBML 类型声明为逻辑类型与可选长度。</summary>
    private static (LogicalDataType Type, int? Length) ParseSqlType(string rawType)
    {
        Match m = SqlTypeRegex().Match(rawType.Trim());
        string baseType = (m.Success ? m.Groups["name"].Value : rawType).ToLowerInvariant();
        int? len = m.Success && int.TryParse(m.Groups["len"].Value, out int parsed) ? parsed : null;
        return baseType switch
        {
            "bigint" or "int8" => (LogicalDataType.BigInteger, null),
            "int" or "integer" or "int4" => (LogicalDataType.Integer, null),
            "smallint" or "int2" => (LogicalDataType.SmallInteger, null),
            "decimal" or "numeric" => (LogicalDataType.Decimal, null),
            "float" or "double" or "real" => (LogicalDataType.Double, null),
            "bool" or "boolean" or "bit" => (LogicalDataType.Boolean, null),
            "nvarchar" => (LogicalDataType.NVarChar, len ?? 100),
            "char" => (LogicalDataType.Char, len ?? 10),
            "text" => (LogicalDataType.Text, null),
            "date" => (LogicalDataType.Date, null),
            "datetime" or "timestamp" or "timestamptz" => (LogicalDataType.DateTime, null),
            "uuid" or "uniqueidentifier" => (LogicalDataType.Guid, null),
            "json" or "jsonb" => (LogicalDataType.Json, null),
            _ => (LogicalDataType.VarChar, len ?? 100)
        };
    }

    [GeneratedRegex(@"Table\s+(?<name>[^\s\{]+)\s*\{(?<body>[\s\S]*?)\}", RegexOptions.IgnoreCase)]
    private static partial Regex DbmlTableRegex();

    [GeneratedRegex(@"^(?<col>[A-Za-z0-9_""`]+)\s+(?<type>[A-Za-z0-9_]+(?:\(\d+(?:,\s*\d+)?\))?)(?:\s*\[(?<settings>[^\]]*)\])?")]
    private static partial Regex DbmlColumnRegex();

    [GeneratedRegex(@"ref:\s*[><\-]+\s*(?<pt>[A-Za-z0-9_""`\.]+)\.(?<pc>[A-Za-z0-9_""`]+)", RegexOptions.IgnoreCase)]
    private static partial Regex DbmlInlineRefRegex();

    [GeneratedRegex(@"Ref(?:\s+[A-Za-z0-9_]+)?\s*:\s*(?<ct>[A-Za-z0-9_""`\.]+)\.(?<cc>[A-Za-z0-9_""`]+)\s*>\s*(?<pt>[A-Za-z0-9_""`\.]+)\.(?<pc>[A-Za-z0-9_""`]+)", RegexOptions.IgnoreCase)]
    private static partial Regex DbmlStandaloneRefRegex();

    [GeneratedRegex(@"^(?<name>[A-Za-z0-9_]+)(?:\((?<len>\d+))?")]
    private static partial Regex SqlTypeRegex();
}
