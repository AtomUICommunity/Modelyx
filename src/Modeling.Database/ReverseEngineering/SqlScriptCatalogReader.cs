using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 跨平台 SQL DDL 逆向目录解析器，支持从 SQL Server、PostgreSQL、MySQL 和 SQL Anywhere 建表与约束脚本构造统一的 <see cref="DatabaseCatalogSnapshot"/>，
/// 可在桌面端和浏览器 WASM 环境下离线完成导出 SQL 与逆向回读的往返验证。
/// </summary>
public sealed partial class SqlScriptCatalogReader : IDatabaseCatalogReader
{
    private const string IdentifierPattern = """(?:"(?:[^"]|"")*"|\[(?:[^\]]|\]\])*\]|`(?:[^`]|``)*`|[\p{L}\p{N}_$#@]+)""";
    private const string QualifiedTablePattern = IdentifierPattern + @"(?:\s*\.\s*" + IdentifierPattern + ")?";
    [GeneratedRegex(@"\G[ \t]*go[ \t]*(?=[\r\n]|\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GoLine();

    // 离线回读时，@ModelyxSchema 与未限定的建表语句对应；同时兼容旧版显式架构和 PowerDesigner 的 @CurrentUser。
    [GeneratedRegex(@"\Gexec(?:ute)?\s+(?:sys\.)?sp_(?:add|update)extendedproperty\s+N?'MS_Description'\s*,\s*N?'(?<text>(?:''|[^'])*)'\s*,\s*N?'(?:user|schema)'\s*,\s*(?:@CurrentUser|@ModelyxSchema|N?'(?<schema>(?:''|[^'])*)')\s*,\s*N?'table'\s*,\s*N?'(?<table>(?:''|[^'])*)'(?:\s*,\s*N?'column'\s*,\s*N?'(?<col>(?:''|[^'])*)')?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExtendedDescription();

    private static void ReadExtendedProperties(string sql, Dictionary<string, Table> tables)
    {
        for (int i = 0; i < sql.Length; i++)
        {
            int end = FindQuotedEnd(sql, i);
            if (end > i) { i = end; continue; }
            if (sql[i] is not ('e' or 'E') || i > 0 && !char.IsWhiteSpace(sql[i - 1])) continue;
            var match = ExtendedDescription().Match(sql, i);
            if (!match.Success) continue;
            i += match.Length - 1;
            string Value(string key) => match.Groups[key].Value.Replace("''", "'", StringComparison.Ordinal);
            bool qualified = match.Groups["schema"].Success;
            if (!TryResolveTable(tables, qualified ? Value("schema") : "dbo", Value("table"), qualified, out var table)
                || table == null) continue;
            if (!match.Groups["col"].Success) table.Comment = Value("text");
            else if (table.Columns.Find(c => c.Code.Equals(Value("col"), StringComparison.OrdinalIgnoreCase)) is { } col)
                col.Comment = Value("text");
        }
    }

    private const string OrderedColumnPattern = IdentifierPattern + @"(?:\s+(?:ASC|DESC))?";
    private const string ColumnListPattern = OrderedColumnPattern + @"(?:\s*,\s*" + OrderedColumnPattern + ")*";
    private const string ForeignKeyPattern = @"(?:CONSTRAINT\s+(?<cname>" + IdentifierPattern + @")\s+)?FOREIGN\s+KEY\s*(?:(?<role>" + IdentifierPattern
        + @")\s*)?\(\s*(?<ccols>" + ColumnListPattern + @")\s*\)\s+REFERENCES\s+(?<parent>" + QualifiedTablePattern
        + @")(?:\s*\(\s*(?<pcols>" + ColumnListPattern + @")\s*\))?(?<tail>.*)$";
    /// <summary>
    /// 初始化 SQL 脚本目录读取器实例。
    /// </summary>
    public SqlScriptCatalogReader()
    {
    }

    /// <summary>
    /// 解析 SQL DDL 脚本，按原顺序提取架构、表、列、主键/唯一约束、物理索引与延迟外键。
    /// </summary>
    /// <param name="sqlScript">SQL DDL 脚本文本。</param>
    /// <param name="dialect">脚本对应的数据库方言。</param>
    /// <param name="sourceName">来源脚本名称。</param>
    /// <returns>包含提取对象及解析诊断的统一目录快照。</returns>
    public DatabaseCatalogSnapshot ParseFromSqlScript(string sqlScript, DatabaseDialectKind dialect, string sourceName)
    {
        DatabaseCatalogSnapshot snapshot = new()
        {
            Dialect = dialect,
            DialectVersion = dialect == DatabaseDialectKind.SqlAnywhere ? "16" : "2022",
            SourceName = string.IsNullOrWhiteSpace(sourceName) ? $"{dialect} SQL 脚本" : sourceName
        };

        if (string.IsNullOrWhiteSpace(sqlScript))
        {
            snapshot.Diagnostics.Add(new ModelDiagnostic(
                "REV001",
                DiagnosticSeverity.Warning,
                "输入的 SQL DDL 脚本为空，未提取到任何表结构。"));
            return snapshot;
        }

        string cleaned = StripSqlComments(sqlScript);
        List<string> statements = SplitStatements(cleaned, dialect == DatabaseDialectKind.SqlServer);

        Dictionary<string, Table> tableLookup = new(StringComparer.OrdinalIgnoreCase);
        List<string> inlineReferences = [];

        // 第一遍：解析 CREATE TABLE
        foreach (string stmt in statements)
        {
            Match createTableMatch = CreateTableHeaderRegex().Match(stmt);
            if (!createTableMatch.Success)
            {
                continue;
            }

            (string schema, string tableCode, _) = ParseQualifiedIdentifier(createTableMatch.Groups["name"].Value, dialect);
            string? body = ExtractParenthesizedBody(stmt, createTableMatch.Index + createTableMatch.Length - 1);
            if (body is null)
            {
                snapshot.Diagnostics.Add(new ModelDiagnostic(
                    "REV002",
                    DiagnosticSeverity.Warning,
                    $"无法定位表“{tableCode}”的列定义括号体，已跳过该语句。",
                    location: tableCode));
                continue;
            }

            Table table = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Schema = schema,
                DisplayName = tableCode,
                Code = tableCode
            };

            if (!string.IsNullOrWhiteSpace(schema) && !snapshot.Schemas.Contains(schema, StringComparer.OrdinalIgnoreCase))
            {
                snapshot.Schemas.Add(schema);
            }

            ParseTableBodyItems(body, table, dialect, createTableMatch.Groups["name"].Value, inlineReferences, snapshot.Diagnostics);
            snapshot.Tables.Add(table);
            tableLookup[NormalizeLookupKey(schema, tableCode)] = table;
        }

        // 第二遍：解析 CREATE [UNIQUE] INDEX 与 ALTER TABLE ... ADD CONSTRAINT ... FOREIGN KEY
        foreach (string stmt in statements.Concat(inlineReferences))
        {
            Match indexMatch = CreateIndexRegex().Match(stmt);
            if (indexMatch.Success)
            {
                ParseCreateIndex(indexMatch, dialect, tableLookup, snapshot.Diagnostics);
                continue;
            }

            Match alterFkMatch = AlterTableForeignKeyRegex().Match(stmt);
            if (alterFkMatch.Success)
            {
                ParseAlterTableForeignKey(alterFkMatch, dialect, tableLookup, snapshot);
                continue;
            }

            if (dialect == DatabaseDialectKind.SqlServer)
                ReadExtendedProperties(stmt, tableLookup);

            Match commentMatch = CommentStatementRegex().Match(stmt);
            if (commentMatch.Success)
            {
                ApplyComment(commentMatch, dialect, tableLookup);
            }
        }

        if (snapshot.Tables.Count == 0)
        {
            snapshot.Diagnostics.Add(new ModelDiagnostic(
                "REV003",
                DiagnosticSeverity.Warning,
                "脚本中未识别到有效的 CREATE TABLE 语句。",
                suggestion: "请确认脚本包含标准 CREATE TABLE 语句。"));
        }

        return snapshot;
    }

    /// <summary>
    /// 逐项解析 CREATE TABLE 括号内的列定义和表级约束（PRIMARY KEY、UNIQUE）。
    /// </summary>
    /// <param name="body">括号内的逗号分隔定义体。</param>
    /// <param name="table">目标表对象。</param>
    /// <param name="dialect">用于识别该方言的原生列类型与内联引用。</param>
    /// <param name="tableIdentifier">原始表限定名，用于暂存本表内联外键。</param>
    /// <param name="inlineReferences">等待表及其键全部解析后绑定的原生外键。</param>
    /// <param name="diagnostics">诊断集合。</param>
    private static void ParseTableBodyItems(string body, Table table, DatabaseDialectKind dialect, string tableIdentifier,
        List<string> inlineReferences, List<ModelDiagnostic> diagnostics)
    {
        List<Match> keys = [];
        foreach (string rawItem in SplitTopLevelCommaItems(body))
        {
            string item = rawItem.Trim();
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }

            Match keyConstraintMatch = TableKeyConstraintRegex().Match(item);
            if (keyConstraintMatch.Success)
            {
                keys.Add(keyConstraintMatch);
                continue;
            }

            if (dialect == DatabaseDialectKind.SqlAnywhere && InlineForeignKeyRegex().IsMatch(item))
            {
                inlineReferences.Add($"ALTER TABLE {tableIdentifier} ADD {item}");
                continue;
            }

            if (item.StartsWith("FOREIGN KEY", StringComparison.OrdinalIgnoreCase)
                || item.StartsWith("CHECK", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Column? column = ParseColumnDefinition(item, table, dialect, diagnostics);
            if (column is not null)
            {
                table.Columns.Add(column);
            }
        }

        // 允许先声明表级键再声明列，避免因为定义顺序漏掉键成员。
        foreach (Match match in keys)
        {
            string keyName = UnquoteIdentifier(match.Groups["cname"].Value);
            bool isPrimary = match.Groups["kind"].Value.StartsWith("PRIMARY", StringComparison.OrdinalIgnoreCase);
            List<string> columns = ParseIdentifierList(match.Groups["cols"].Value);
            List<string> columnIds = columns.Select(code => table.Columns.FirstOrDefault(c => c.Code.Equals(code, StringComparison.OrdinalIgnoreCase))?.Id)
                .OfType<string>().ToList();
            if (columnIds.Count > 0 && columnIds.Count == columns.Count)
            {
                table.Keys.Add(new TableKey
                {
                    Name = keyName.Length > 0 ? keyName : $"{(isPrimary ? "PK" : "UQ")}_{table.Code}",
                    IsPrimary = isPrimary,
                    ColumnIds = columnIds
                });
            }
            else
            {
                diagnostics.Add(new ModelDiagnostic("REV007", DiagnosticSeverity.Warning,
                    $"表“{table.GetQualifiedCode()}”的键“{keyName}”含未定义列，已跳过该键。", table.Id));
            }
        }
    }

    /// <summary>
    /// 解析单个 SQL 列定义行（提取列名、类型、长度/精度/小数位、可空性、自增与默认值）。
    /// </summary>
    /// <param name="item">单列 SQL 定义文本。</param>
    /// <param name="table">所属表。</param>
    /// <param name="dialect">指定原生类型与自增解释的数据库方言。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>解析得到的列对象；格式无法识别时返回 <c>null</c>。</returns>
    private static Column? ParseColumnDefinition(string item, Table table, DatabaseDialectKind dialect, List<ModelDiagnostic> diagnostics)
    {
        Match colMatch = ColumnDefinitionRegex().Match(item);
        if (!colMatch.Success)
        {
            diagnostics.Add(new ModelDiagnostic(
                "REV004",
                DiagnosticSeverity.Warning,
                $"表“{table.Code}”中无法识别的定义项已忽略：{item}",
                location: table.GetQualifiedCode()));
            return null;
        }

        string code = UnquoteIdentifier(colMatch.Groups["col"].Value);
        string rawType = colMatch.Groups["type"].Value.Trim();
        string typeArgs = colMatch.Groups["args"].Value.Trim();
        string rest = colMatch.Groups["rest"].Value;

        (LogicalDataType logicalType, int? length, int? precision, int? scale) = MapSqlTypeToLogical(rawType, typeArgs, dialect);
        string? family = null;
        bool numeric = false;
        if (dialect == DatabaseDialectKind.SqlServer)
        {
            string type = rawType.ToUpperInvariant();
            numeric = type == "NUMERIC";
            if ((numeric || type == "DECIMAL") && !typeArgs.Contains(',')) scale = null;
            if (type == "DATETIME") family = "DT";
            if (typeArgs.Equals("MAX", StringComparison.OrdinalIgnoreCase))
            {
                family = type switch { "VARCHAR" => "VAMAX", "NVARCHAR" => "VMBTMAX", "VARBINARY" => "VBINMAX", _ => null };
                if (family != null) length = null;
                if (family == "VMBTMAX") logicalType = LogicalDataType.NVarChar;
            }
        }
        string columnSyntax = SqlStringRegex().Replace(rest, match => new string(' ', match.Length));
        bool isNotNull = Regex.IsMatch(columnSyntax, @"\bNOT\s+NULL\b", RegexOptions.IgnoreCase);
        bool isInlinePrimary = Regex.IsMatch(columnSyntax, @"\bPRIMARY\s+KEY\b", RegexOptions.IgnoreCase);
        bool isIdentity = Regex.IsMatch(columnSyntax, @"\b(IDENTITY|AUTO_INCREMENT)\b", RegexOptions.IgnoreCase);

        string? defaultValue = null;
        Match defaultMatch = DefaultClauseRegex().Match(columnSyntax);
        if (defaultMatch.Success)
        {
            string expression = rest[(defaultMatch.Index + defaultMatch.Length)..].TrimStart();
            defaultValue = expression.StartsWith('(')
                ? ExtractParenthesizedBody(expression, 0)?.Trim()
                : DefaultExpressionRegex().Match(expression).Value;
            if (dialect == DatabaseDialectKind.SqlAnywhere && string.Equals(defaultValue, "AUTOINCREMENT", StringComparison.OrdinalIgnoreCase))
            {
                isIdentity = true;
                defaultValue = null;
            }
        }

        Column column = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            DisplayName = code,
            Code = code,
            LogicalType = logicalType,
            Length = length,
            Precision = precision,
            Scale = scale,
            PreferNumeric = numeric,
            ConceptualType = family,
            IsNullable = !isNotNull && !isInlinePrimary,
            IsIdentity = isIdentity,
            DefaultValue = defaultValue
        };

        // 处理行内 PRIMARY KEY 语法
        if (isInlinePrimary)
        {
            table.Keys.Add(new TableKey
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = $"PK_{table.Code}",
                IsPrimary = true,
                ColumnIds = [column.Id]
            });
        }

        return column;
    }

    /// <summary>
    /// 解析 CREATE [UNIQUE] INDEX 语句并绑定到对应表及索引列排序方向。
    /// </summary>
    /// <param name="match">正则匹配结果。</param>
    /// <param name="dialect">数据库方言。</param>
    /// <param name="tableLookup">已解析表字典。</param>
    /// <param name="diagnostics">诊断集合。</param>
    private static void ParseCreateIndex(
        Match match,
        DatabaseDialectKind dialect,
        Dictionary<string, Table> tableLookup,
        List<ModelDiagnostic> diagnostics)
    {
        bool isUnique = !string.IsNullOrWhiteSpace(match.Groups["unique"].Value);
        string indexName = UnquoteIdentifier(match.Groups["idx"].Value);
        (string schema, string tableCode, bool qualified) = ParseQualifiedIdentifier(match.Groups["tbl"].Value, dialect);

        if (!TryResolveTable(tableLookup, schema, tableCode, qualified, out Table? table) || table is null)
        {
            diagnostics.Add(new ModelDiagnostic(
                "REV005",
                DiagnosticSeverity.Warning,
                $"索引“{indexName}”指向的表“{tableCode}”不在当前脚本中，已跳过。",
                location: indexName));
            return;
        }

        List<IndexColumn> idxCols = [];
        foreach (string rawPart in SplitTopLevelCommaItems(match.Groups["cols"].Value))
        {
            string trimmed = rawPart.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            Match order = IndexColumnRegex().Match(trimmed);
            string colCode = UnquoteIdentifier(order.Groups["column"].Value);
            IndexSortDirection dir = string.Equals(order.Groups["direction"].Value, "DESC", StringComparison.OrdinalIgnoreCase)
                ? IndexSortDirection.Descending
                : IndexSortDirection.Ascending;

            Column? col = table.Columns.FirstOrDefault(c => string.Equals(c.Code, colCode, StringComparison.OrdinalIgnoreCase));
            if (col is not null)
            {
                idxCols.Add(new IndexColumn { ColumnId = col.Id, Direction = dir });
            }
        }

        if (idxCols.Count > 0)
        {
            table.Indexes.Add(new TableIndex
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = indexName,
                IsUnique = isUnique,
                Columns = idxCols
            });
        }
    }

    /// <summary>
    /// 解析 ALTER TABLE ... ADD CONSTRAINT ... FOREIGN KEY 语句并保留复合列顺序及 ON UPDATE / ON DELETE 规则。
    /// </summary>
    /// <param name="match">正则匹配结果。</param>
    /// <param name="dialect">数据库方言。</param>
    /// <param name="tableLookup">表字典。</param>
    /// <param name="snapshot">目标目录快照。</param>
    private static void ParseAlterTableForeignKey(
        Match match,
        DatabaseDialectKind dialect,
        Dictionary<string, Table> tableLookup,
        DatabaseCatalogSnapshot snapshot)
    {
        (string childSchema, string childCode, bool childQualified) = ParseQualifiedIdentifier(match.Groups["child"].Value, dialect);
        (string parentSchema, string parentCode, bool parentQualified) = ParseQualifiedIdentifier(match.Groups["parent"].Value, dialect);
        string constraintName = UnquoteIdentifier(match.Groups["role"].Success ? match.Groups["role"].Value : match.Groups["cname"].Value);

        if (!TryResolveTable(tableLookup, childSchema, childCode, childQualified, out Table? childTable) || childTable is null
            || !TryResolveTable(tableLookup, parentSchema, parentCode, parentQualified, out Table? parentTable) || parentTable is null)
        {
            snapshot.Diagnostics.Add(new ModelDiagnostic(
                "REV006",
                DiagnosticSeverity.Warning,
                $"外键“{constraintName}”关联的表（{childCode} → {parentCode}）未完整解析，已跳过。",
                location: constraintName));
            return;
        }

        List<string> childColCodes = ParseIdentifierList(match.Groups["ccols"].Value);
        List<string> parentColCodes = match.Groups["pcols"].Success
            ? ParseIdentifierList(match.Groups["pcols"].Value)
            : parentTable.GetPrimaryKey()?.ColumnIds.Select(parentTable.FindColumn).OfType<Column>().Select(column => column.Code).ToList() ?? [];

        List<ForeignKeyColumnPair> pairs = [];
        int pairCount = Math.Min(childColCodes.Count, parentColCodes.Count);
        for (int i = 0; i < pairCount; i++)
        {
            Column? childCol = childTable.Columns.FirstOrDefault(c => string.Equals(c.Code, childColCodes[i], StringComparison.OrdinalIgnoreCase));
            Column? parentCol = parentTable.Columns.FirstOrDefault(c => string.Equals(c.Code, parentColCodes[i], StringComparison.OrdinalIgnoreCase));
            if (childCol is not null && parentCol is not null)
            {
                pairs.Add(new ForeignKeyColumnPair { ParentColumnId = parentCol.Id, ChildColumnId = childCol.Id });
            }
        }

        if (pairs.Count == 0 || pairs.Count != childColCodes.Count || pairs.Count != parentColCodes.Count)
        {
            snapshot.Diagnostics.Add(new ModelDiagnostic("REV008", DiagnosticSeverity.Warning,
                $"外键“{constraintName}”的父子列无法完整配对，已跳过该关系。", childTable.Id));
            return;
        }

        // 优先匹配父表对应列组成的唯一键或主键
        TableKey? targetKey = parentTable.Keys.FirstOrDefault(k =>
            k.ColumnIds.Count == pairs.Count
            && k.ColumnIds.Zip(pairs).All(tuple => string.Equals(tuple.First, tuple.Second.ParentColumnId, StringComparison.Ordinal)))
            ?? parentTable.GetPrimaryKey();

        string tail = match.Groups["tail"].Value;
        snapshot.ForeignKeys.Add(new ForeignKey
        {
            Id = Guid.NewGuid().ToString("N"),
            DisplayName = constraintName.Length > 0 ? constraintName : $"FK_{childTable.Code}_{parentTable.Code}",
            ConstraintName = constraintName.Length > 0 ? constraintName : $"FK_{childTable.Code}_{parentTable.Code}",
            ParentTableId = parentTable.Id,
            ChildTableId = childTable.Id,
            TargetKeyId = targetKey?.Id ?? string.Empty,
            ColumnPairs = pairs,
            UpdateAction = ParseReferentialAction(tail, "UPDATE"),
            DeleteAction = ParseReferentialAction(tail, "DELETE")
        });
    }

    /// <summary>
    /// 还原标准 COMMENT ON 语句中的表或列注释及其字符串转义。
    /// </summary>
    /// <param name="match">COMMENT ON 语句的命名捕获组。</param>
    /// <param name="dialect">用于判断无所有者表的默认架构。</param>
    /// <param name="tableLookup">已识别并完成列绑定的表索引。</param>
    private static void ApplyComment(Match match, DatabaseDialectKind dialect, Dictionary<string, Table> tableLookup)
    {
        bool isColumn = match.Groups["kind"].Value.Equals("COLUMN", StringComparison.OrdinalIgnoreCase);
        MatchCollection identifiers = SqlIdentifierRegex().Matches(match.Groups["object"].Value);
        int tablePartCount = identifiers.Count - (isColumn ? 1 : 0);
        if (tablePartCount is < 1 or > 2)
        {
            return;
        }

        string tableIdentifier = string.Join('.', identifiers.Take(tablePartCount).Select(item => item.Value));
        (string schema, string tableCode, bool qualified) = ParseQualifiedIdentifier(tableIdentifier, dialect);
        if (!TryResolveTable(tableLookup, schema, tableCode, qualified, out Table? table) || table is null)
        {
            return;
        }

        string literal = match.Groups["text"].Value;
        string comment = literal[1..^1].Replace("''", "'", StringComparison.Ordinal);
        if (!isColumn)
        {
            table.Comment = comment;
        }
        else if (table.Columns.FirstOrDefault(column => column.Code.Equals(UnquoteIdentifier(identifiers[^1].Value), StringComparison.OrdinalIgnoreCase)) is { } target)
        {
            target.Comment = comment;
        }
    }

    /// <summary>
    /// 从外键子句尾缀中解析 ON UPDATE 或 ON DELETE 动作规则。
    /// </summary>
    /// <param name="tail">外键语句尾缀。</param>
    /// <param name="eventName">事件名称（UPDATE 或 DELETE）。</param>
    /// <returns>对应的引用动作枚举值。</returns>
    private static ReferentialAction ParseReferentialAction(string tail, string eventName)
    {
        Match m = Regex.Match(tail, $@"\bON\s+{eventName}\s+(?<act>CASCADE|SET\s+NULL|SET\s+DEFAULT|RESTRICT|NO\s+ACTION)\b", RegexOptions.IgnoreCase);
        if (!m.Success)
        {
            return ReferentialAction.NoAction;
        }

        string normalized = Regex.Replace(m.Groups["act"].Value.Trim().ToUpperInvariant(), @"\s+", " ");
        return normalized switch
        {
            "CASCADE" => ReferentialAction.Cascade,
            "SET NULL" => ReferentialAction.SetNull,
            "SET DEFAULT" => ReferentialAction.SetDefault,
            "RESTRICT" => ReferentialAction.Restrict,
            _ => ReferentialAction.NoAction
        };
    }

    /// <summary>
    /// 将多方言物理 SQL 数据类型反向映射为统一逻辑类型与长度/精度/小数位参数。
    /// </summary>
    /// <param name="rawType">SQL 类型主名称。</param>
    /// <param name="args">括号内的参数文本（如 <c>18, 2</c> 或 <c>120</c>）。</param>
    /// <param name="dialect">用于处理 CHAR 与 SQL Anywhere 原生类型的语义。</param>
    /// <returns>映射后的逻辑类型与参数元组。</returns>
    private static (LogicalDataType Type, int? Length, int? Precision, int? Scale) MapSqlTypeToLogical(string rawType, string args, DatabaseDialectKind dialect)
    {
        string normalized = Regex.Replace(rawType.Trim().ToUpperInvariant(), @"\s+", " ");
        int? arg1 = null;
        int? arg2 = null;

        if (!string.IsNullOrWhiteSpace(args) && !string.Equals(args, "MAX", StringComparison.OrdinalIgnoreCase))
        {
            string[] parts = args.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 1 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int p1))
            {
                arg1 = p1;
            }

            if (parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int p2))
            {
                arg2 = p2;
            }
        }

        return normalized switch
        {
            "INT" or "INTEGER" => (LogicalDataType.Integer, null, null, null),
            "BIGINT" => (LogicalDataType.BigInteger, null, null, null),
            "SMALLINT" => (LogicalDataType.SmallInteger, null, null, null),
            "DECIMAL" or "NUMERIC" when dialect == DatabaseDialectKind.SqlAnywhere =>
                (LogicalDataType.Decimal, null, arg1, arg2 ?? (arg1.HasValue ? 0 : null)),
            "DECIMAL" or "NUMERIC" => (LogicalDataType.Decimal, null, arg1 ?? 18, arg2 ?? 0),
            "FLOAT" or "DOUBLE" or "DOUBLE PRECISION" or "REAL" => (LogicalDataType.Double, null, null, null),
            "BIT" or "BOOLEAN" or "BOOL" or "TINYINT" => (LogicalDataType.Boolean, null, null, null),
            "NVARCHAR" or "NCHAR" when string.Equals(args, "MAX", StringComparison.OrdinalIgnoreCase) => (LogicalDataType.Text, null, null, null),
            "NVARCHAR" => (LogicalDataType.NVarChar, arg1 ?? 255, null, null),
            "VARCHAR" or "CHARACTER VARYING" => (LogicalDataType.VarChar, arg1 ?? 255, null, null),
            "CHAR" when arg1 == 36 && dialect != DatabaseDialectKind.SqlAnywhere => (LogicalDataType.Guid, null, null, null),
            "CHAR" => (LogicalDataType.Char, arg1 ?? 1, null, null),
            "TEXT" or "LONGTEXT" or "MEDIUMTEXT" or "LONG VARCHAR" or "LONG NVARCHAR" => (LogicalDataType.Text, null, null, null),
            "DATE" => (LogicalDataType.Date, null, null, null),
            "DATETIME" or "DATETIME2" or "TIMESTAMP" => (LogicalDataType.DateTime, null, null, null),
            "DATETIMEOFFSET" or "TIMESTAMPTZ" or "TIMESTAMP WITH TIME ZONE" => (LogicalDataType.Timestamp, null, null, null),
            "UNIQUEIDENTIFIER" or "UUID" => (LogicalDataType.Guid, null, null, null),
            "VARBINARY" or "BINARY" or "BYTEA" or "BLOB" or "LONG BINARY" => (LogicalDataType.Binary, arg1, null, null),
            "JSON" or "JSONB" => (LogicalDataType.Json, null, null, null),
            _ => (LogicalDataType.NVarChar, arg1 ?? 255, null, null)
        };
    }

    /// <summary>
    /// 移除 SQL 脚本中的单行注释（--）与块注释（/* ... */）。
    /// </summary>
    /// <param name="sql">原始脚本。</param>
    /// <returns>清理注释后的脚本文本。</returns>
    private static string StripSqlComments(string sql)
    {
        StringBuilder cleaned = new(sql.Length);
        for (int index = 0; index < sql.Length; index++)
        {
            int quotedEnd = FindQuotedEnd(sql, index);
            if (quotedEnd > index)
            {
                cleaned.Append(sql.AsSpan(index, quotedEnd - index + 1));
                index = quotedEnd;
            }
            else if (sql.AsSpan(index).StartsWith("--", StringComparison.Ordinal))
            {
                int end = sql.AsSpan(index + 2).IndexOfAny('\r', '\n');
                index = end < 0 ? sql.Length - 1 : index + end + 1;
                cleaned.Append(' ');
            }
            else if (sql.AsSpan(index).StartsWith("/*", StringComparison.Ordinal))
            {
                int end = sql.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = end < 0 ? sql.Length - 1 : end + 1;
                cleaned.Append(' ');
            }
            else
            {
                cleaned.Append(sql[index]);
            }
        }

        return cleaned.ToString();
    }

    /// <summary>
    /// 定位字符串或带定界标识符的结尾，跳过成对转义的同类定界符。
    /// </summary>
    /// <param name="text">包含原始 SQL 片段的文本。</param>
    /// <param name="start">待检查的起始位置。</param>
    /// <returns>未开启定界时返回起点，已经开启时返回封闭符位置或文本末尾。</returns>
    private static int FindQuotedEnd(string text, int start)
    {
        char close = text[start] switch { '[' => ']', '\'' or '"' or '`' => text[start], _ => '\0' };
        if (close == '\0')
        {
            return start;
        }

        for (int index = start + 1; index < text.Length; index++)
        {
            if (text[index] != close)
            {
                continue;
            }
            if (index + 1 >= text.Length || text[index + 1] != close)
            {
                return index;
            }
            index++;
        }

        return text.Length - 1;
    }

    /// <summary>
    /// 按分号切分 SQL 语句（跳过单引号字符串内的分号）。
    /// </summary>
    /// <param name="sql">去注释后的 SQL 文本。</param>
    /// <returns>语句集合。</returns>
    private static List<string> SplitStatements(string sql, bool splitBatches)
    {
        List<string> results = [];
        int start = 0;

        for (int i = 0; i < sql.Length; i++)
        {
            int quotedEnd = FindQuotedEnd(sql, i);
            if (quotedEnd > i)
            {
                i = quotedEnd;
            }
            else if (splitBatches && (i == 0 || sql[i - 1] is '\n' or '\r')
                     && (sql[i] is 'g' or 'G' or ' ' or '\t') && GoLine().Match(sql, i) is { Success: true } batch)
            {
                var part = sql[start..i].Trim();
                if (part.Length > 0) results.Add(part);
                start = i + batch.Length;
                i = start - 1;
            }
            else if (sql[i] == ';')
            {
                string part = sql[start..i].Trim();
                if (!string.IsNullOrWhiteSpace(part))
                {
                    results.Add(part);
                }

                start = i + 1;
            }
        }

        if (start < sql.Length)
        {
            string tail = sql[start..].Trim();
            if (!string.IsNullOrWhiteSpace(tail))
            {
                results.Add(tail);
            }
        }

        return results;
    }

    /// <summary>
    /// 从给定左括号位置提取与之平衡匹配的括号内部文本。
    /// </summary>
    /// <param name="text">完整语句文本。</param>
    /// <param name="openParenIndex">左括号索引位置。</param>
    /// <returns>括号内部文本；括号不匹配时返回 <c>null</c>。</returns>
    private static string? ExtractParenthesizedBody(string text, int openParenIndex)
    {
        if (openParenIndex < 0 || openParenIndex >= text.Length || text[openParenIndex] != '(')
        {
            return null;
        }

        int depth = 0;
        for (int i = openParenIndex; i < text.Length; i++)
        {
            int quotedEnd = FindQuotedEnd(text, i);
            if (quotedEnd > i)
            {
                i = quotedEnd;
            }
            else if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')' && --depth == 0)
            {
                return text[(openParenIndex + 1)..i];
            }
        }

        return null;
    }

    /// <summary>
    /// 按顶层逗号切分列表项，忽略嵌套括号和引号内部的逗号（例如 DECIMAL(18, 2)）。
    /// </summary>
    /// <param name="body">逗号分隔文本。</param>
    /// <returns>顶层切分后的各项。</returns>
    private static List<string> SplitTopLevelCommaItems(string body)
    {
        List<string> items = [];
        int depth = 0;
        int start = 0;

        for (int i = 0; i < body.Length; i++)
        {
            int quotedEnd = FindQuotedEnd(body, i);
            if (quotedEnd > i)
            {
                i = quotedEnd;
            }
            else if (body[i] == '(')
            {
                depth++;
            }
            else if (body[i] == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (body[i] == ',' && depth == 0)
            {
                items.Add(body[start..i]);
                start = i + 1;
            }
        }

        if (start <= body.Length)
        {
            items.Add(body[start..]);
        }

        return items;
    }

    /// <summary>
    /// 解析逗号分隔的标识符列表并去除方言定界符。
    /// </summary>
    /// <param name="rawList">原始列清单文本。</param>
    /// <returns>清理定界符后的列名列表。</returns>
    private static List<string> ParseIdentifierList(string rawList)
    {
        return SplitTopLevelCommaItems(rawList)
            .Select(item => UnquoteIdentifier(IndexColumnRegex().Match(item.Trim()).Groups["column"].Value))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList();
    }

    /// <summary>
    /// 拆解带架构或无架构的表标识符（如 <c>[dbo].[Orders]</c>、<c>"public"."Orders"</c>、<c>`Orders`</c>）。
    /// </summary>
    /// <param name="rawQualifiedName">原始限定表名。</param>
    /// <param name="dialect">数据库方言，用于补全缺省架构名。</param>
    /// <returns>架构名、表名以及架构是否由源脚本显式指定。</returns>
    private static (string Schema, string TableCode, bool ExplicitSchema) ParseQualifiedIdentifier(string rawQualifiedName, DatabaseDialectKind dialect)
    {
        MatchCollection parts = SqlIdentifierRegex().Matches(rawQualifiedName);
        if (parts.Count == 2)
        {
            return (UnquoteIdentifier(parts[0].Value), UnquoteIdentifier(parts[1].Value), true);
        }

        string defaultSchema = dialect switch
        {
            DatabaseDialectKind.PostgreSql => "public",
            DatabaseDialectKind.MySql or DatabaseDialectKind.SqlAnywhere => string.Empty,
            _ => "dbo"
        };

        return (defaultSchema, UnquoteIdentifier(rawQualifiedName), false);
    }

    /// <summary>
    /// 去除方括号、双引号或反引号定界符并还原内部转义。
    /// </summary>
    /// <param name="raw">原始标识符。</param>
    /// <returns>裸标识符文本。</returns>
    private static string UnquoteIdentifier(string raw)
    {
        string trimmed = raw.Trim();
        if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length >= 2)
        {
            return trimmed[1..^1].Replace("]]", "]", StringComparison.Ordinal);
        }

        if (trimmed.StartsWith('"') && trimmed.EndsWith('"') && trimmed.Length >= 2)
        {
            return trimmed[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal);
        }

        if (trimmed.StartsWith('`') && trimmed.EndsWith('`') && trimmed.Length >= 2)
        {
            return trimmed[1..^1].Replace("``", "`", StringComparison.Ordinal);
        }

        return trimmed;
    }

    /// <summary>
    /// 优先按架构和表名查找，未限定架构的引用可回退到唯一的同名表。
    /// </summary>
    /// <param name="tableLookup">表字典。</param>
    /// <param name="schema">架构名。</param>
    /// <param name="tableCode">表标识符。</param>
    /// <param name="explicitSchema">源脚本是否明确限定目标架构。</param>
    /// <param name="table">输出匹配表。</param>
    /// <returns>是否命中。</returns>
    private static bool TryResolveTable(Dictionary<string, Table> tableLookup, string schema, string tableCode, bool explicitSchema, out Table? table)
    {
        if (tableLookup.TryGetValue(NormalizeLookupKey(schema, tableCode), out table))
        {
            return true;
        }

        if (!explicitSchema && tableLookup.Values.Where(candidate => candidate.Code.Equals(tableCode, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray() is [var unambiguous])
        {
            table = unambiguous;
            return true;
        }

        return false;
    }

    /// <summary>
    /// 构造统一的架构限定名查找键。
    /// </summary>
    /// <param name="schema">架构名。</param>
    /// <param name="tableCode">表名。</param>
    /// <returns>查找键。</returns>
    private static string NormalizeLookupKey(string schema, string tableCode)
    {
        return $"{schema}\0{tableCode}";
    }

    /// <summary>
    /// 匹配 CREATE TABLE 语句头部的编译期正则表达式。
    /// </summary>
    /// <returns>正则表达式实例。</returns>
    [GeneratedRegex(@"^\s*CREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?(?<name>" + QualifiedTablePattern + @")\s*\(", RegexOptions.IgnoreCase)]
    private static partial Regex CreateTableHeaderRegex();

    /// <summary>
    /// 匹配表级主键或唯一约束定义的编译期正则表达式。
    /// </summary>
    /// <returns>正则表达式实例。</returns>
    [GeneratedRegex(@"^(?:CONSTRAINT\s+(?<cname>" + IdentifierPattern + @")\s+)?(?<kind>PRIMARY\s+KEY|UNIQUE)(?:\s+CLUSTERED)?\s*\(\s*(?<cols>" + ColumnListPattern + @")\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex TableKeyConstraintRegex();

    /// <summary>
    /// 匹配单列定义的编译期正则表达式（支持带空格的类型名如 DOUBLE PRECISION）。
    /// </summary>
    /// <returns>正则表达式实例。</returns>
    [GeneratedRegex(@"^(?<col>" + IdentifierPattern + @")\s+(?<type>TIMESTAMP\s+WITH\s+TIME\s+ZONE|DOUBLE\s+PRECISION|CHARACTER\s+VARYING|LONG\s+(?:NVARCHAR|VARCHAR|BINARY)|[A-Za-z0-9_]+)(?:\s*\((?<args>[^)]+)\))?(?<rest>.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ColumnDefinitionRegex();

    /// <summary>
    /// 匹配 CREATE [UNIQUE] INDEX 语句的编译期正则表达式。
    /// </summary>
    /// <returns>正则表达式实例。</returns>
    [GeneratedRegex(@"^\s*CREATE\s+(?<unique>UNIQUE\s+)?(?:CLUSTERED\s+|NONCLUSTERED\s+)?INDEX\s+(?:IF\s+NOT\s+EXISTS\s+)?(?<idx>" + IdentifierPattern + @")\s+ON\s+(?<tbl>" + QualifiedTablePattern + @")\s*\(\s*(?<cols>" + ColumnListPattern + @")\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex CreateIndexRegex();

    /// <summary>
    /// 匹配 ALTER TABLE ADD CONSTRAINT FOREIGN KEY 语句的编译期正则表达式。
    /// </summary>
    /// <returns>正则表达式实例。</returns>
    [GeneratedRegex(@"^\s*ALTER\s+TABLE\s+(?<child>" + QualifiedTablePattern + @")\s+ADD\s+" + ForeignKeyPattern, RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex AlterTableForeignKeyRegex();

    /// <summary>匹配推迟到第二遍绑定的 SQL Anywhere 表级外键。</summary>
    [GeneratedRegex("^" + ForeignKeyPattern, RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex InlineForeignKeyRegex();

    /// <summary>拆分限定名的各段，保留定界符内的点号。</summary>
    [GeneratedRegex(IdentifierPattern)]
    private static partial Regex SqlIdentifierRegex();

    /// <summary>匹配列名及可选的升降序标记。</summary>
    [GeneratedRegex(@"^(?<column>" + IdentifierPattern + @")(?:\s+(?<direction>ASC|DESC))?$", RegexOptions.IgnoreCase)]
    private static partial Regex IndexColumnRegex();

    /// <summary>标记只属于字符串值的内容，以便识别列属性中的 SQL 关键字。</summary>
    [GeneratedRegex("'(?:[^']|'')*'")]
    private static partial Regex SqlStringRegex();

    /// <summary>查找列的默认值关键字，并排除 GENERATED BY DEFAULT AS IDENTITY 的固定语法。</summary>
    [GeneratedRegex(@"\bDEFAULT\b(?=\s)(?!\s+AS\s+IDENTITY\b)", RegexOptions.IgnoreCase)]
    private static partial Regex DefaultClauseRegex();

    /// <summary>捕获一项可直接保存的缺省值，包括 SQL Anywhere 的多词关键字和转义字符串。</summary>
    [GeneratedRegex(@"^(?:N?'(?:[^']|'')*'|GLOBAL\s+AUTOINCREMENT(?:\s*\(\s*\d+\s*\))?|(?:CURRENT\s+)?UTC\s+TIMESTAMP|CURRENT\s+(?:REMOTE\s+USER|TIMESTAMP|TIME|DATE|DATABASE|PUBLISHER|USER)|LAST\s+USER|[^\s,]+)", RegexOptions.IgnoreCase)]
    private static partial Regex DefaultExpressionRegex();

    /// <summary>匹配标准表注释与列注释，保留多行字符串值。</summary>
    [GeneratedRegex(@"^COMMENT\s+ON\s+(?<kind>TABLE|COLUMN)\s+(?<object>" + IdentifierPattern + @"(?:\s*\.\s*" + IdentifierPattern + @"){0,2})\s+IS\s+(?<text>'(?:[^']|'')*')$", RegexOptions.IgnoreCase)]
    private static partial Regex CommentStatementRegex();
}
