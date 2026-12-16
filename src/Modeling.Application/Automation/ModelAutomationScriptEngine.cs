using System.Text.RegularExpressions;
using Modeling.Application.Diagnostics;
using Modeling.Application.Sessions;
using Modeling.Application.Validation;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Automation;

/// <summary>
/// 跨平台模型自动化脚本引擎（支持 Windows/Linux/macOS/WASM），提供与 VBScript 自动化对等的批量建模、重命名、审计列注入、元模型检查与循环迭代能力。
/// </summary>
public sealed partial class ModelAutomationScriptEngine : IModelAutomationScriptEngine
{
    private readonly IModelValidator _validator;

    /// <summary>
    /// 初始化模型自动化脚本引擎实例。
    /// </summary>
    /// <param name="validator">可选模型校验器（供脚本中的 <c>CHECK MODEL</c> 命令调用）。</param>
    public ModelAutomationScriptEngine(IModelValidator? validator = null)
    {
        _validator = validator ?? new ModelValidator();
    }

    /// <summary>
    /// 解析并执行自动化脚本；若包含模型修改操作则自动封装进单步可撤销会话事务。
    /// </summary>
    /// <param name="session">目标文档会话。</param>
    /// <param name="script">脚本文本。</param>
    /// <returns>脚本执行结果。</returns>
    public ScriptExecutionResult Execute(DocumentSession session, string script)
    {
        ArgumentNullException.ThrowIfNull(session);
        ScriptExecutionResult result = new();
        if (string.IsNullOrWhiteSpace(script))
        {
            result.Success = true;
            result.OutputLines.Add("[Script] 脚本内容为空，未执行任何操作。");
            return result;
        }

        string[] rawLines = script.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        List<(int LineNo, string Text)> commands = [];
        for (int i = 0; i < rawLines.Length; i++)
        {
            string trimmed = rawLines[i].Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#') || trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith('\''))
            {
                continue;
            }
            commands.Add((i + 1, trimmed));
        }

        try
        {
            int mutations = 0;
            List<string> logs = [];

            // 先在克隆文档上试跑以验证语法与语义，确认无异常后再原子提交进单步撤销栈
            ModelDocument dryRun = session.Document.Clone();
            ExecuteBlock(dryRun, commands, 0, commands.Count, null, logs, ref mutations);

            if (mutations > 0)
            {
                session.ExecuteEdit("执行模型自动化脚本", doc =>
                {
                    int liveMutations = 0;
                    List<string> liveLogs = [];
                    ExecuteBlock(doc, commands, 0, commands.Count, null, liveLogs, ref liveMutations);
                    logs = liveLogs;
                    mutations = liveMutations;
                });
            }

            result.Success = true;
            result.ModifiedCount = mutations;
            result.OutputLines.AddRange(logs);
            return result;
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.ErrorMessage = ex.Message;
            result.OutputLines.Add($"[Error] {ex.Message}");
            return result;
        }
    }

    /// <summary>
    /// 按行解释执行脚本语句块，支持 <c>FOREACH TABLE ... END</c> 循环迭代。
    /// </summary>
    private void ExecuteBlock(
        ModelDocument doc,
        List<(int LineNo, string Text)> lines,
        int start,
        int end,
        Table? loopTable,
        List<string> logs,
        ref int mutations)
    {
        for (int i = start; i < end; i++)
        {
            (int lineNo, string text) = lines[i];

            if (text.Equals("FOREACH TABLE", StringComparison.OrdinalIgnoreCase)
                || text.Equals("FOR EACH table IN ActiveModel.Tables", StringComparison.OrdinalIgnoreCase))
            {
                int closeIndex = FindMatchingEnd(lines, i + 1, end);
                if (closeIndex < 0)
                {
                    throw new InvalidOperationException($"第 {lineNo} 行：FOREACH TABLE 缺少对应的 END 结束标记。");
                }

                foreach (Table table in doc.Tables.ToList())
                {
                    ExecuteBlock(doc, lines, i + 1, closeIndex, table, logs, ref mutations);
                }

                i = closeIndex;
                continue;
            }

            ExecuteSingleStatement(doc, lineNo, text, loopTable, logs, ref mutations);
        }
    }

    /// <summary>查找与当前 <c>FOREACH</c> 匹配的 <c>END</c> 语句行索引。</summary>
    private static int FindMatchingEnd(List<(int LineNo, string Text)> lines, int start, int end)
    {
        int depth = 1;
        for (int i = start; i < end; i++)
        {
            string t = lines[i].Text;
            if (t.StartsWith("FOREACH", StringComparison.OrdinalIgnoreCase) || t.StartsWith("FOR EACH", StringComparison.OrdinalIgnoreCase))
                depth++;
            else if (t.Equals("END", StringComparison.OrdinalIgnoreCase) || t.Equals("NEXT", StringComparison.OrdinalIgnoreCase))
            {
                depth--;
                if (depth == 0) return i;
            }
        }
        return -1;
    }

    /// <summary>解释并执行单条自动化脚本命令。</summary>
    private void ExecuteSingleStatement(
        ModelDocument doc,
        int lineNo,
        string raw,
        Table? loopTable,
        List<string> logs,
        ref int mutations)
    {
        string text = Interpolate(raw, doc, loopTable);

        // 1. PRINT / OUTPUT
        Match printMatch = PrintRegex().Match(text);
        if (printMatch.Success)
        {
            logs.Add(Unquote(printMatch.Groups[1].Value.Trim()));
            return;
        }

        // 2. CHECK MODEL
        if (text.Equals("CHECK MODEL", StringComparison.OrdinalIgnoreCase))
        {
            IReadOnlyList<ModelDiagnostic> diags = _validator.Validate(doc);
            int errs = diags.Count(d => d.Severity == DiagnosticSeverity.Error);
            int warns = diags.Count(d => d.Severity == DiagnosticSeverity.Warning);
            logs.Add($"[CheckModel] 共发现 {diags.Count} 条诊断（错误 {errs} / 警告 {warns}）。");
            return;
        }

        // 3. CREATE TABLE <Code> ["<DisplayName>"] [SCHEMA <Schema>]
        Match createTable = CreateTableRegex().Match(text);
        if (createTable.Success)
        {
            string code = createTable.Groups["code"].Value;
            string display = string.IsNullOrWhiteSpace(createTable.Groups["name"].Value) ? code : createTable.Groups["name"].Value;
            string schema = string.IsNullOrWhiteSpace(createTable.Groups["schema"].Value) ? "dbo" : createTable.Groups["schema"].Value;
            if (doc.Tables.Any(t => string.Equals(t.Code, code, StringComparison.OrdinalIgnoreCase)))
            {
                logs.Add($"[Skip] 表 {code} 已存在。");
                return;
            }

            Table tbl = new() { Schema = schema, Code = code, DisplayName = display };
            doc.Tables.Add(tbl);
            Diagram? er = doc.Diagrams.FirstOrDefault(d => d.Kind == DiagramKind.PhysicalEr);
            if (er is not null)
            {
                int idx = er.TableSymbols.Count;
                er.TableSymbols.Add(new TableSymbol { TableId = tbl.Id, X = 80 + (idx % 4) * 280, Y = 80 + (idx / 4) * 200, Width = 220, Height = 120 });
            }
            mutations++;
            logs.Add($"[CreateTable] 已创建表 {schema}.{code}（{display}）。");
            return;
        }

        // 4. ADD COLUMN <TableCode>.<ColCode> <Type> [LEN <N>] [NOT NULL] [PK] [COMMENT "<Text>"]
        Match addCol = AddColumnRegex().Match(text);
        if (addCol.Success)
        {
            string tableCode = addCol.Groups["table"].Value;
            string colCode = addCol.Groups["col"].Value;
            Table? target = ResolveTable(doc, tableCode, loopTable);
            if (target is null) throw new InvalidOperationException($"第 {lineNo} 行：未找到目标表“{tableCode}”。");

            if (!Enum.TryParse<LogicalDataType>(addCol.Groups["type"].Value, true, out LogicalDataType logicalType))
            {
                logicalType = LogicalDataType.VarChar;
            }

            int? len = int.TryParse(addCol.Groups["len"].Value, out int parsedLen) ? parsedLen : null;
            bool notNull = addCol.Groups["notnull"].Success || addCol.Groups["pk"].Success;
            Column col = new()
            {
                Code = colCode,
                DisplayName = colCode,
                LogicalType = logicalType,
                Length = len,
                IsNullable = !notNull,
                Comment = addCol.Groups["comment"].Value
            };
            target.Columns.Add(col);
            if (addCol.Groups["pk"].Success)
            {
                TableKey? pk = target.GetPrimaryKey();
                if (pk is null)
                {
                    target.Keys.Add(new TableKey { Name = $"PK_{target.Code}", IsPrimary = true, ColumnIds = [col.Id] });
                }
                else if (!pk.ColumnIds.Contains(col.Id))
                {
                    pk.ColumnIds.Add(col.Id);
                }
            }
            mutations++;
            logs.Add($"[AddColumn] 已为表 {target.Code} 新增列 {col.Code} ({logicalType})。");
            return;
        }

        // 5. SET TABLE <Code|CURRENT> <COMMENT|SCHEMA|PACKAGE|TABLESPACE> "<Value>"
        Match setTable = SetTableRegex().Match(text);
        if (setTable.Success)
        {
            Table? target = ResolveTable(doc, setTable.Groups["table"].Value, loopTable);
            if (target is null) throw new InvalidOperationException($"第 {lineNo} 行：未找到目标表“{setTable.Groups["table"].Value}”。");
            string prop = setTable.Groups["prop"].Value.ToUpperInvariant();
            string val = setTable.Groups["val"].Value;
            switch (prop)
            {
                case "COMMENT": target.Comment = val; break;
                case "SCHEMA": target.Schema = val; break;
                case "PACKAGE": target.AssignPackagePath(val); break;
                case "TABLESPACE": target.Tablespace = val; break;
            }
            mutations++;
            logs.Add($"[SetTable] 已更新 {target.Code}.{prop} = \"{val}\"。");
            return;
        }

        // 6. PREFIX TABLES "<Prefix>"
        Match prefixMatch = PrefixTablesRegex().Match(text);
        if (prefixMatch.Success)
        {
            string prefix = prefixMatch.Groups[1].Value;
            int count = 0;
            foreach (Table t in doc.Tables)
            {
                if (!t.Code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    t.Code = prefix + t.Code;
                    count++;
                }
            }
            mutations += count;
            logs.Add($"[PrefixTables] 已为 {count} 张表添加前缀“{prefix}”。");
            return;
        }

        // 7. 批量大小写标准化
        if (text.Equals("UPPERCASE TABLES", StringComparison.OrdinalIgnoreCase))
        {
            foreach (Table t in doc.Tables) { t.Code = t.Code.ToUpperInvariant(); mutations++; }
            logs.Add($"[Rename] 已将 {doc.Tables.Count} 张表的代码转为大写。");
            return;
        }
        if (text.Equals("LOWERCASE TABLES", StringComparison.OrdinalIgnoreCase))
        {
            foreach (Table t in doc.Tables) { t.Code = t.Code.ToLowerInvariant(); mutations++; }
            logs.Add($"[Rename] 已将 {doc.Tables.Count} 张表的代码转为小写。");
            return;
        }
        if (text.Equals("UPPERCASE COLUMNS", StringComparison.OrdinalIgnoreCase))
        {
            foreach (Table t in doc.Tables) foreach (Column c in t.Columns) { c.Code = c.Code.ToUpperInvariant(); mutations++; }
            logs.Add("[Rename] 已将全模型列代码转为大写。");
            return;
        }
        if (text.Equals("LOWERCASE COLUMNS", StringComparison.OrdinalIgnoreCase))
        {
            foreach (Table t in doc.Tables) foreach (Column c in t.Columns) { c.Code = c.Code.ToLowerInvariant(); mutations++; }
            logs.Add("[Rename] 已将全模型列代码转为小写。");
            return;
        }

        // 8. ADD AUDIT COLUMNS（批量注入企业公共审计列）
        if (text.Equals("ADD AUDIT COLUMNS", StringComparison.OrdinalIgnoreCase))
        {
            int added = 0;
            foreach (Table t in doc.Tables)
            {
                if (!t.Columns.Any(c => c.Code.Equals("CreatedAt", StringComparison.OrdinalIgnoreCase)))
                {
                    t.Columns.Add(new Column { Code = "CreatedAt", DisplayName = "创建时间", LogicalType = LogicalDataType.DateTime, IsNullable = false, Comment = "审计创建时间" });
                    added++;
                }
                if (!t.Columns.Any(c => c.Code.Equals("UpdatedAt", StringComparison.OrdinalIgnoreCase)))
                {
                    t.Columns.Add(new Column { Code = "UpdatedAt", DisplayName = "更新时间", LogicalType = LogicalDataType.DateTime, IsNullable = true, Comment = "审计更新时间" });
                    added++;
                }
                if (!t.Columns.Any(c => c.Code.Equals("CreatedBy", StringComparison.OrdinalIgnoreCase)))
                {
                    t.Columns.Add(new Column { Code = "CreatedBy", DisplayName = "创建人", LogicalType = LogicalDataType.VarChar, Length = 64, IsNullable = true, Comment = "审计创建账号" });
                    added++;
                }
            }
            mutations += added;
            logs.Add($"[Audit] 已批量注入 {added} 个企业审计列。");
            return;
        }

        throw new InvalidOperationException($"第 {lineNo} 行：无法识别的脚本语句“{raw}”。");
    }

    /// <summary>按表代码或当前循环上下文解析目标物理表。</summary>
    private static Table? ResolveTable(ModelDocument doc, string tableRef, Table? loopTable)
    {
        if (tableRef.Equals("CURRENT", StringComparison.OrdinalIgnoreCase) && loopTable is not null)
        {
            return loopTable;
        }
        return doc.Tables.FirstOrDefault(t => string.Equals(t.Code, tableRef, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>替换脚本语句中的模型及当前表占位变量。</summary>
    private static string Interpolate(string text, ModelDocument doc, Table? loopTable)
    {
        string result = text
            .Replace("{Model.Name}", doc.DisplayName, StringComparison.OrdinalIgnoreCase)
            .Replace("{Model.Tables.Count}", doc.Tables.Count.ToString(), StringComparison.OrdinalIgnoreCase);
        if (loopTable is not null)
        {
            result = result
                .Replace("{Table.Code}", loopTable.Code, StringComparison.OrdinalIgnoreCase)
                .Replace("{Table.Name}", loopTable.DisplayName, StringComparison.OrdinalIgnoreCase)
                .Replace("{Table.Schema}", loopTable.Schema, StringComparison.OrdinalIgnoreCase);
        }
        return result;
    }

    /// <summary>去除首尾双引号。</summary>
    private static string Unquote(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value[1..^1] : value;

    [GeneratedRegex(@"^(?:PRINT|OUTPUT)\s+(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex PrintRegex();

    [GeneratedRegex(@"^CREATE\s+TABLE\s+(?<code>[A-Za-z_][A-Za-z0-9_]*)(?:\s+""(?<name>[^""]+)"")?(?:\s+SCHEMA\s+(?<schema>[A-Za-z_][A-Za-z0-9_]*))?$", RegexOptions.IgnoreCase)]
    private static partial Regex CreateTableRegex();

    [GeneratedRegex(@"^ADD\s+COLUMN\s+(?<table>[A-Za-z_][A-Za-z0-9_]*)\.(?<col>[A-Za-z_][A-Za-z0-9_]*)\s+(?<type>[A-Za-z0-9_]+)(?:\s+LEN\s+(?<len>\d+))?(?<notnull>\s+NOT\s+NULL)?(?<pk>\s+PK)?(?:\s+COMMENT\s+""(?<comment>[^""]*)"")?$", RegexOptions.IgnoreCase)]
    private static partial Regex AddColumnRegex();

    [GeneratedRegex(@"^SET\s+TABLE\s+(?<table>[A-Za-z_][A-Za-z0-9_]*)\s+(?<prop>COMMENT|SCHEMA|PACKAGE|TABLESPACE)\s+""(?<val>[^""]*)""$", RegexOptions.IgnoreCase)]
    private static partial Regex SetTableRegex();

    [GeneratedRegex(@"^PREFIX\s+TABLES\s+""([^""]+)""$", RegexOptions.IgnoreCase)]
    private static partial Regex PrefixTablesRegex();
}
