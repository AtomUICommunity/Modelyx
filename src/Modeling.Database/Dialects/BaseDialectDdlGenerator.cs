using System.Text;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Application.Validation;
using Modeling.Domain.Configuration;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.Dialects;

/// <summary>
/// 多方言确定性 DDL 生成器的公共抽象基类，统一编排“架构 → 序列 → 表与候选键/检查约束 → 物理/过滤索引 → 延迟外键 → 视图/触发器/过程 → 注释”的有序输出流程，
/// 并原生支持由可编辑 DBMS <c>.xdb</c> 配置驱动的类型映射模板。
/// </summary>
public abstract class BaseDialectDdlGenerator : IDdlGenerator
{
    private readonly IModelValidator _validator;
    private DbmsProfile? _activeProfile;

    /// <summary>
    /// 使用模型校验器初始化方言 DDL 生成基类。
    /// </summary>
    /// <param name="validator">模型规则校验器。</param>
    protected BaseDialectDdlGenerator(IModelValidator validator)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    }

    /// <summary>
    /// 获取当前生成器对应的目标数据库方言枚举值。
    /// </summary>
    public abstract DatabaseDialectKind Dialect { get; }

    /// <summary>
    /// 为模型文档生成完全确定性的有序 DDL 执行计划（移动图形符号或重排图纸不会影响输出文本）。
    /// </summary>
    /// <param name="document">源物理模型文档。</param>
    /// <returns>包含分段语句、完整脚本及诊断信息的生成计划。</returns>
    public DdlGenerationPlan Generate(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return GenerateCore(document, [.. _validator.Validate(document)]);
    }

    /// <summary>执行写出阶段，只报告生成器自己的问题。存在无法完整生成的定义时禁止返回可写出的半份脚本。</summary>
    internal DatabaseScriptResult GenerateScript(ModelDocument document)
    {
        var plan = GenerateCore(document, []);
        var script = plan.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) ? string.Empty : plan.FullScript;
        return new(script, plan.Diagnostics);
    }

    /// <summary>按依赖顺序组装各方言共用的 SQL；预览额外携带默认校验结果。</summary>
    private DdlGenerationPlan GenerateCore(ModelDocument document, List<ModelDiagnostic> diagnostics)
    {
        _activeProfile = document.DbmsProfiles.FirstOrDefault(p => p.Dialect == Dialect);
        DdlGenerationPlan plan = new()
        {
            Dialect = Dialect,
            Diagnostics = diagnostics,
            HasCyclicForeignKeys = diagnostics.Any(item => string.Equals(item.Code, "MDL031", StringComparison.Ordinal))
        };

        try
        {
            // 按架构名与表标识符固定排序，保证同一模型每次生成完全一致的确定性输出
            List<Table> orderedTables = document.Tables
                .OrderBy(t => t.Schema, StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t.Id, StringComparer.Ordinal)
                .ToList();

            // 仅跳过源文件本身没有列的占位定义，悬空列引用仍按错误阻断。
            foreach (var t in orderedTables.Where(t => t.IsSourcePlaceholder && t.Columns.Count == 0
                && t.Keys.Count == 0 && t.Indexes.Count == 0
                && !document.ForeignKeys.Any(f => f.ParentTableId == t.Id || f.ChildTableId == t.Id)).ToArray())
            {
                orderedTables.Remove(t);
                diagnostics.Add(new("DDL021", DiagnosticSeverity.Warning, $"源表“{t.GetQualifiedCode()}”没有字段，已跳过建表。", t.Id));
            }

            // 原生键和其 LinkedObject 索引只写一次，保留模型中的原始名称和索引。
            if (Dialect == DatabaseDialectKind.SqlServer)
            {
                for (int i = 0; i < orderedTables.Count; i++)
                {
                    var table = orderedTables[i];
                    if (!table.Indexes.Any(idx => idx.LinkedKeyId != null || idx.IsSourcePlaceholder)
                        && !table.Keys.Any(k => k.Name == "Identifier_1" || k.IsSourcePlaceholder)) continue;
                    var copy = table.Clone();
                    foreach (var key in copy.Keys.Where(k => k.IsSourcePlaceholder && k.ColumnIds.Count == 0
                        && !document.ForeignKeys.Any(f => f.TargetKeyId == k.Id)).ToArray())
                    {
                        diagnostics.Add(new("DDL022", DiagnosticSeverity.Warning, $"表“{copy.Code}”的键“{key.Name}”未指定列，已跳过。", key.Id));
                        copy.Keys.Remove(key);
                    }
                    foreach (var idx in copy.Indexes.Where(idx => idx.IsSourcePlaceholder && idx.Columns.Count == 0).ToArray())
                    {
                        diagnostics.Add(new("DDL023", DiagnosticSeverity.Warning, $"表“{copy.Code}”的索引“{idx.Name}”未指定列，已跳过。", idx.Id));
                        copy.Indexes.Remove(idx);
                    }
                    foreach (var key in copy.Keys)
                    {
                        var backing = copy.Indexes.FirstOrDefault(idx => idx.LinkedKeyId == key.Id && idx.IsUnique
                            && idx.Columns.Select(c => c.ColumnId).SequenceEqual(key.ColumnIds));
                        if (backing != null)
                        {
                            key.Name = backing.Name;
                            copy.Indexes.Remove(backing);
                        }
                        else if (key.IsPrimary && key.Name == "Identifier_1") key.Name = $"PK_{copy.Code}";
                    }
                    orderedTables[i] = copy;
                }
            }

            // 1. 生成非默认架构创建语句
            IEnumerable<string> schemas = document.Schemas
                .Concat(orderedTables.Select(t => t.Schema))
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);

            foreach (string schema in schemas)
            {
                string? schemaSql = BuildCreateSchemaSql(schema);
                if (!string.IsNullOrWhiteSpace(schemaSql))
                {
                    plan.Statements.Add(new DdlStatement("Schema", $"创建架构 {schema}", schemaSql));
                }
            }

            // 1.5 生成数据库序列（CREATE SEQUENCE）
            foreach (DatabaseSequence seq in document.Sequences
                .OrderBy(s => s.Schema, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            {
                string? seqSql = BuildCreateSequenceSql(seq);
                if (!string.IsNullOrWhiteSpace(seqSql))
                {
                    plan.Statements.Add(new DdlStatement("Sequence", $"创建序列 {seq.Name}", seqSql, seq.Id));
                }
                else diagnostics.Add(new("DDL006", DiagnosticSeverity.Error, $"无法为目标方言生成序列“{seq.Name}”。", seq.Id));
            }

            // SQLite 的外键属于子表定义；其他方言在索引之后统一生成 ALTER TABLE。
            Dictionary<string, List<string>> inlineConstraints = new(StringComparer.Ordinal);
            List<DdlStatement> deferredConstraints = [];
            List<ForeignKey> orderedForeignKeys = document.ForeignKeys
                .OrderBy(fk => fk.ConstraintName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(fk => fk.Id, StringComparer.Ordinal)
                .ToList();

            foreach (ForeignKey fk in orderedForeignKeys)
            {
                Table? parentTable = document.FindTable(fk.ParentTableId);
                Table? childTable = document.FindTable(fk.ChildTableId);
                if (parentTable != null && childTable != null && fk.UnmappedReference
                    && fk.ColumnPairs.Count == 0 && string.IsNullOrEmpty(fk.TargetKeyId))
                {
                    diagnostics.Add(new("DDL024", DiagnosticSeverity.Warning, $"引用“{fk.ConstraintName}”没有连接列，未生成外键。", fk.Id));
                    continue;
                }
                if (parentTable is null || childTable is null || fk.ColumnPairs.Count == 0 ||
                    fk.ColumnPairs.Any(p => parentTable.FindColumn(p.ParentColumnId) is null || childTable.FindColumn(p.ChildColumnId) is null))
                {
                    diagnostics.Add(new("DDL003", DiagnosticSeverity.Error, $"引用“{fk.ConstraintName}”的表或连接列不完整，无法生成外键。", fk.Id));
                    continue;
                }

                string? clause = BuildForeignKeyClause(fk, parentTable, childTable, diagnostics);
                if (clause is null) continue;
                if (Dialect == DatabaseDialectKind.Sqlite)
                {
                    if (!inlineConstraints.TryGetValue(childTable.Id, out var constraints))
                        inlineConstraints[childTable.Id] = constraints = [];
                    constraints.Add(clause);
                }
                else
                {
                    string sql = $"{Keyword("ALTER TABLE")} {FormatTableName(childTable)} {Keyword("ADD")} {clause};";
                    deferredConstraints.Add(new DdlStatement("ForeignKey", $"添加外键 {fk.ConstraintName}", sql, fk.Id));
                }
            }

            if (inlineConstraints.Count > 0)
                plan.Statements.Add(new DdlStatement("Pragma", "启用 SQLite 外键检查", "PRAGMA foreign_keys = ON;"));

            // 2. 生成 CREATE TABLE（含列定义、主键、唯一约束与检查约束）
            foreach (Table table in orderedTables)
            {
                if (table.Columns.Count == 0)
                {
                    diagnostics.Add(new("DDL001", DiagnosticSeverity.Error, $"表“{table.GetQualifiedCode()}”没有列，无法生成 CREATE TABLE。", table.Id));
                    continue;
                }

                string createTableSql = BuildCreateTableSql(table, diagnostics, inlineConstraints.GetValueOrDefault(table.Id));
                plan.Statements.Add(new DdlStatement("Table", $"创建表 {table.GetQualifiedCode()}", createTableSql, table.Id));
            }

            // 3. 生成物理索引 CREATE [UNIQUE] INDEX（含过滤谓词 WHERE 与禁用状态标注）
            foreach (Table table in orderedTables)
            {
                List<TableIndex> orderedIndexes = table.Indexes
                    .OrderBy(idx => idx.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(idx => idx.Id, StringComparer.Ordinal)
                    .ToList();

                foreach (TableIndex index in orderedIndexes)
                {
                    if (index.Columns.Count == 0 || index.Columns.Any(c => table.FindColumn(c.ColumnId) is null))
                    {
                        diagnostics.Add(new("DDL002", DiagnosticSeverity.Error, $"索引“{index.Name}”的列不完整，无法生成索引。", index.Id));
                        continue;
                    }
                    string? indexSql = BuildCreateIndexSql(table, index);
                    if (!string.IsNullOrWhiteSpace(indexSql))
                    {
                        plan.Statements.Add(new DdlStatement("Index", $"创建索引 {index.Name}", indexSql, table.Id) { ObjectName = index.Name });
                    }
                }
            }

            // 支持 ALTER TABLE 的方言在所有表和索引建成后再添加外键，允许循环引用。
            plan.Statements.AddRange(deferredConstraints);

            // 5. 生成数据库视图、触发器与存储过程
            foreach (DatabaseView view in document.Views
                .OrderBy(v => v.Schema, StringComparer.OrdinalIgnoreCase)
                .ThenBy(v => v.Code, StringComparer.OrdinalIgnoreCase))
            {
                string? viewSql = BuildCreateViewSql(view);
                if (!string.IsNullOrWhiteSpace(viewSql))
                {
                    plan.Statements.Add(new DdlStatement("View", $"创建视图 {view.GetQualifiedCode()}", viewSql, view.Id));
                }
                else diagnostics.Add(new("DDL007", DiagnosticSeverity.Error, $"无法生成视图“{view.DisplayName}”，请检查代码和查询。", view.Id));
            }

            foreach (DatabaseTrigger trigger in document.Triggers
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
            {
                Table? ownerTable = document.FindTable(trigger.TableId);
                if (ownerTable is null)
                {
                    diagnostics.Add(new("DDL004", DiagnosticSeverity.Error, $"触发器“{trigger.Name}”的目标表不存在，无法生成触发器。", trigger.Id));
                    continue;
                }

                string? triggerSql = BuildCreateTriggerSql(trigger, ownerTable);
                if (!string.IsNullOrWhiteSpace(triggerSql))
                {
                    plan.Statements.Add(new DdlStatement("Trigger", $"创建触发器 {trigger.Name}", triggerSql, trigger.Id));
                }
                else diagnostics.Add(new("DDL008", DiagnosticSeverity.Error, $"无法生成触发器“{trigger.Name}”，请检查定义及方言支持。", trigger.Id));
            }

            foreach (StoredProcedure procedure in document.StoredProcedures
                .OrderBy(p => p.Schema, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            {
                string? procSql = BuildCreateProcedureSql(procedure);
                if (!string.IsNullOrWhiteSpace(procSql))
                {
                    plan.Statements.Add(new DdlStatement("Procedure", $"创建存储过程 {procedure.Name}", procSql, procedure.Id));
                }
                else diagnostics.Add(new("DDL009", DiagnosticSeverity.Error, $"无法生成存储过程“{procedure.Name}”，请检查定义及方言支持。", procedure.Id));
            }

            // 5.5 生成数据库同义词、权限授予与多维立方体定义
            foreach (DatabaseSynonym synonym in document.Synonyms
                .OrderBy(s => s.Schema, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            {
                string? synSql = BuildCreateSynonymSql(synonym);
                if (!string.IsNullOrWhiteSpace(synSql))
                {
                    plan.Statements.Add(new DdlStatement("Synonym", $"创建同义词 {synonym.Name}", synSql, synonym.Id));
                }
            }

            foreach (DatabaseGrant grant in document.Grants
                .OrderBy(g => g.PrincipalName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.TargetObjectName, StringComparer.OrdinalIgnoreCase))
            {
                string? grantSql = BuildGrantSql(grant);
                if (!string.IsNullOrWhiteSpace(grantSql))
                {
                    plan.Statements.Add(new DdlStatement("Grant", $"授予权限 {grant.PrincipalName}", grantSql, grant.Id));
                }
            }

            foreach (MultidimensionalCube cube in document.Cubes
                .OrderBy(c => c.Code, StringComparer.OrdinalIgnoreCase))
            {
                string? cubeSql = BuildMultidimensionalCubeSummarySql(cube, document);
                if (!string.IsNullOrWhiteSpace(cubeSql))
                {
                    plan.Statements.Add(new DdlStatement("Cube", $"多维模型立方体 {cube.Code}", cubeSql, cube.Id));
                }
            }

            // 6. 生成表与列注释语句
            foreach (Table table in orderedTables)
            {
                foreach (DdlStatement commentStmt in BuildCommentStatements(table))
                {
                    plan.Statements.Add(commentStmt);
                }
            }

            var omissions = diagnostics.Where(d => d.Code is "DDL021" or "DDL022" or "DDL023" or "DDL024")
                .Select(d => $"-- {d.Code} {d.Message.ReplaceLineEndings(" ")}").ToList();
            plan.FullScript = AssembleFullScript(document, plan.Statements);
            if (omissions.Count > 0 && plan.FullScript.Length > 0)
                plan.FullScript = string.Join(Environment.NewLine, omissions) + Environment.NewLine + plan.FullScript;
            return plan;
        }
        finally
        {
            _activeProfile = null;
        }
    }

    /// <summary>
    /// 按目标方言规则对单个标识符进行安全定界符转义。
    /// </summary>
    /// <param name="identifier">原始标识符。</param>
    /// <returns>转义后的安全标识符。</returns>
    protected abstract string QuoteIdentifier(string identifier);

    /// <summary>旧版审计列保存了固定提示语。仅在生成 SQL 时忽略这些占位值，保留原模型。</summary>
    protected static string? ColumnDescription(Column column)
    {
        var comment = column.Comment?.Trim();
        if (!string.IsNullOrEmpty(comment) && comment is not
            ("由写入方维护。" or "由写入方在新增记录时填写。" or "由写入方在修改记录时填写。"))
        {
            return column.Comment;
        }

        return string.IsNullOrWhiteSpace(column.DisplayName) || column.DisplayName == column.Code
            ? null : column.DisplayName;
    }

    /// <summary>仅调整生成器自身的关键字，不改变标识符、表达式和字符串常量。</summary>
    protected virtual string Keyword(string text) => text;

    /// <summary>
    /// 按目标方言规则组合带架构前缀的表限定名。
    /// </summary>
    /// <param name="table">物理表对象。</param>
    /// <returns>带定界符的表限定名。</returns>
    protected virtual string FormatTableName(Table table)
    {
        return string.IsNullOrWhiteSpace(table.Schema)
            ? QuoteIdentifier(table.Code)
            : $"{QuoteIdentifier(table.Schema)}.{QuoteIdentifier(table.Code)}";
    }

    /// <summary>
    /// 生成指定架构的创建语句；若该架构为内置默认架构或当前方言不使用架构则返回 <c>null</c>。
    /// </summary>
    /// <param name="schema">架构名称。</param>
    /// <returns>架构创建 SQL 或 <c>null</c>。</returns>
    protected abstract string? BuildCreateSchemaSql(string schema);

    /// <summary>
    /// 将逻辑列类型与长度/精度参数映射为目标方言的物理 SQL 类型文本。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">方言诊断收集器。</param>
    /// <returns>目标方言物理类型声明。</returns>
    protected abstract string MapColumnDataType(Column column, List<ModelDiagnostic> diagnostics);

    /// <summary>
    /// 格式化单列在 CREATE TABLE 中的完整声明行。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">方言诊断收集器。</param>
    /// <returns>列定义 SQL 片段。</returns>
    protected abstract string BuildColumnDefinition(Column column, List<ModelDiagnostic> diagnostics);

    /// <summary>
    /// 解析列的最终物理 SQL 类型：优先使用列显式覆写，其次应用当前方言自定义 <c>.xdb</c> <see cref="DbmsProfile"/> 映射模板，最后回退方言默认映射。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>生效的物理类型文本。</returns>
    internal string ResolveEffectiveColumnType(Column column, List<ModelDiagnostic> diagnostics, DbmsProfile? profile)
    {
        if (!string.IsNullOrWhiteSpace(column.DialectTypeOverride))
        {
            return column.DialectTypeOverride;
        }

        DbmsTypeMappingRule? customRule = profile?.TypeMappings
            .FirstOrDefault(m => m.LogicalType == column.LogicalType && !string.IsNullOrWhiteSpace(m.PhysicalTypeTemplate));
        if (customRule is not null)
        {
            int scale = Dialect == DatabaseDialectKind.SqlServer ? column.EffectiveScale : column.Scale ?? 2;
            return customRule.PhysicalTypeTemplate
                .Replace("{Length}", (column.Length ?? 255).ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{len}", (column.Length ?? 255).ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{Precision}", (column.Precision ?? 18).ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{p}", (column.Precision ?? 18).ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{Scale}", scale.ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{s}", scale.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        return column.Format(Dialect) ?? MapColumnDataType(column, diagnostics);
    }

    /// <summary>
    /// 生成数据库序列创建语句（CREATE SEQUENCE）。
    /// </summary>
    /// <param name="sequence">序列对象定义。</param>
    /// <returns>CREATE SEQUENCE SQL 语句或 <c>null</c>。</returns>
    protected virtual string? BuildCreateSequenceSql(DatabaseSequence sequence)
    {
        string qualified = string.IsNullOrWhiteSpace(sequence.Schema)
            ? QuoteIdentifier(sequence.Name)
            : $"{QuoteIdentifier(sequence.Schema)}.{QuoteIdentifier(sequence.Name)}";

        StringBuilder sb = new();
        sb.Append($"CREATE SEQUENCE {qualified} START WITH {sequence.StartWith} INCREMENT BY {sequence.IncrementBy}");
        if (sequence.MinValue.HasValue)
        {
            sb.Append($" MINVALUE {sequence.MinValue.Value}");
        }

        if (sequence.MaxValue.HasValue)
        {
            sb.Append($" MAXVALUE {sequence.MaxValue.Value}");
        }

        sb.Append(sequence.IsCycle ? " CYCLE;" : " NO CYCLE;");
        return sb.ToString();
    }

    /// <summary>
    /// 生成数据库同义词创建语句（SQL Server / Oracle / DB2 / SAP HANA / SQL Anywhere 输出原生 <c>CREATE SYNONYM</c>；PostgreSQL / MySQL / SQLite 自动降级为兼容视图别名）。
    /// </summary>
    /// <param name="synonym">同义词定义。</param>
    /// <returns>同义词创建 SQL 或 <c>null</c>。</returns>
    protected virtual string? BuildCreateSynonymSql(DatabaseSynonym synonym)
    {
        if (string.IsNullOrWhiteSpace(synonym.Name) || string.IsNullOrWhiteSpace(synonym.TargetObjectName))
        {
            return null;
        }

        string qualified = string.IsNullOrWhiteSpace(synonym.Schema) || Dialect == DatabaseDialectKind.Sqlite
            ? QuoteIdentifier(synonym.Name)
            : $"{QuoteIdentifier(synonym.Schema)}.{QuoteIdentifier(synonym.Name)}";

        if (Dialect is DatabaseDialectKind.PostgreSql or DatabaseDialectKind.MySql or DatabaseDialectKind.Sqlite)
        {
            return $"-- {Dialect} 不原生支持 CREATE SYNONYM，自动降级为只读视图别名\nCREATE VIEW {qualified} AS SELECT * FROM {synonym.TargetObjectName.Trim()};";
        }

        return $"CREATE SYNONYM {qualified} FOR {synonym.TargetObjectName.Trim()};";
    }

    /// <summary>
    /// 生成数据库角色/用户权限授予语句（<c>GRANT ... ON ... TO ...</c>）。
    /// </summary>
    /// <param name="grant">权限授予定义。</param>
    /// <returns>权限授予 SQL 或 <c>null</c>。</returns>
    protected virtual string? BuildGrantSql(DatabaseGrant grant)
    {
        if (string.IsNullOrWhiteSpace(grant.PrincipalName) || string.IsNullOrWhiteSpace(grant.TargetObjectName))
        {
            return null;
        }

        string privileges = string.IsNullOrWhiteSpace(grant.Privileges) ? "SELECT" : grant.Privileges.Trim();
        return $"GRANT {privileges} ON {grant.TargetObjectName.Trim()} TO {QuoteIdentifier(grant.PrincipalName.Trim())};";
    }

    /// <summary>
    /// 生成多维星型/雪花模型立方体的分析视图与元数据注释脚本。
    /// </summary>
    /// <param name="cube">多维立方体定义。</param>
    /// <param name="document">所属模型文档。</param>
    /// <returns>多维模型摘要 SQL 片段或 <c>null</c>。</returns>
    protected virtual string? BuildMultidimensionalCubeSummarySql(MultidimensionalCube cube, ModelDocument document)
    {
        Table? fact = document.FindTable(cube.FactTableId);
        if (fact is null)
        {
            return null;
        }

        List<string> dimNames = cube.DimensionTableIds
            .Select(document.FindTable)
            .OfType<Table>()
            .Select(t => t.GetQualifiedCode())
            .ToList();
        string measuresText = cube.Measures.Count == 0 ? "*" : string.Join(", ", cube.Measures);
        string viewName = string.IsNullOrWhiteSpace(cube.Code) ? $"v_cube_{fact.Code}" : $"v_{cube.Code}";
        StringBuilder sb = new();
        sb.AppendLine($"-- Multidimensional Cube: {cube.Name} ({cube.Code})");
        sb.AppendLine($"-- Fact Table: {fact.GetQualifiedCode()} | Dimensions: {(dimNames.Count == 0 ? "None" : string.Join(", ", dimNames))}");
        sb.Append($"CREATE VIEW {QuoteIdentifier(viewName)} AS SELECT {measuresText} FROM {FormatTableName(fact)};");
        return sb.ToString();
    }

    /// <summary>
    /// 生成单张表的 CREATE TABLE 语句（包含全部列、计算列、列级与表级 CHECK 约束、主键及唯一约束）。
    /// </summary>
    /// <param name="table">物理表定义。</param>
    /// <param name="diagnostics">方言诊断收集器。</param>
    /// <returns>完整的 CREATE TABLE SQL 语句。</returns>
    protected virtual string BuildCreateTableSql(Table table, List<ModelDiagnostic> diagnostics, IReadOnlyList<string>? inlineConstraints = null)
    {
        StringBuilder sb = new();
        sb.Append(BuildCreateTableHeader(table)).AppendLine(" (");

        List<string> lines = [];
        foreach (Column column in table.Columns)
        {
            string colSql = !string.IsNullOrWhiteSpace(column.ComputedExpression)
                ? BuildComputedColumnDefinition(column, diagnostics)
                : BuildColumnDefinitionWithProfile(column, diagnostics);

            if (!string.IsNullOrWhiteSpace(column.CheckExpression))
            {
                colSql += $"{Keyword(" CHECK")} ({column.CheckExpression.Trim()})";
            }

            lines.Add("    " + colSql);
        }

        // 先输出主键约束，再按名称确定性输出唯一约束
        IEnumerable<TableKey> orderedKeys = table.Keys
            .OrderByDescending(k => k.IsPrimary)
            .ThenBy(k => k.Name, StringComparer.OrdinalIgnoreCase);

        foreach (TableKey key in orderedKeys)
        {
            List<string> colNames = key.ColumnIds
                .Select(id => table.FindColumn(id))
                .Where(col => col is not null)
                .Select(col => QuoteIdentifier(col!.Code))
                .ToList();

            if (colNames.Count == 0 || colNames.Count != key.ColumnIds.Count)
            {
                diagnostics.Add(new("DDL005", DiagnosticSeverity.Error, $"键“{key.Name}”的列不完整，无法生成约束。", key.Id));
                continue;
            }

            string keyword = key.IsPrimary ? "PRIMARY KEY" : "UNIQUE";
            lines.Add($"    {Keyword("CONSTRAINT")} {QuoteIdentifier(key.Name)} {Keyword(keyword)} ({string.Join(", ", colNames)})");
        }

        // 输出表级 CHECK 约束
        foreach (CheckConstraint check in table.CheckConstraints.Where(c => !string.IsNullOrWhiteSpace(c.Expression)))
        {
            lines.Add($"    {Keyword("CONSTRAINT")} {QuoteIdentifier(check.Name)} {Keyword("CHECK")} ({check.Expression.Trim()})");
        }

        if (inlineConstraints is not null)
            lines.AddRange(inlineConstraints.Select(clause => "    " + clause));
        sb.AppendLine(string.Join(",\n", lines));
        sb.Append(BuildTableSuffix(table));
        if (!string.IsNullOrWhiteSpace(table.PartitionClause))
        {
            sb.Append(' ').Append(table.PartitionClause.Trim());
        }

        sb.Append(';');
        return sb.ToString();
    }

    /// <summary>
    /// 构建 CREATE TABLE 语句头（允许方言如 SAP HANA 覆写为 <c>CREATE COLUMN TABLE</c>）。
    /// </summary>
    /// <param name="table">物理表定义。</param>
    /// <returns>建表头部 SQL 片段。</returns>
    protected virtual string BuildCreateTableHeader(Table table)
    {
        return $"{Keyword("CREATE TABLE")} {FormatTableName(table)}";
    }

    /// <summary>
    /// 构建计算列 SQL 声明（<c>AS (expr)</c>）。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>计算列 SQL 片段。</returns>
    protected virtual string BuildComputedColumnDefinition(Column column, List<ModelDiagnostic> diagnostics)
    {
        return $"{QuoteIdentifier(column.Code)} AS ({column.ComputedExpression!.Trim()})";
    }

    /// <summary>
    /// 当当前文档配置了自定义 <c>.xdb</c> <see cref="DbmsProfile"/> 类型映射时优先注入映射后的类型，否则沿用子类默认列定义。
    /// </summary>
    /// <param name="column">列定义。</param>
    /// <param name="diagnostics">诊断集合。</param>
    /// <returns>列定义 SQL 片段。</returns>
    private string BuildColumnDefinitionWithProfile(Column column, List<ModelDiagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(column.DialectTypeOverride)
            && (column.Format(Dialect) != null || _activeProfile?.TypeMappings.Any(m => m.LogicalType == column.LogicalType) == true))
        {
            Column temp = column.Clone();
            temp.DialectTypeOverride = ResolveEffectiveColumnType(column, diagnostics, _activeProfile);
            return BuildColumnDefinition(temp, diagnostics);
        }

        return BuildColumnDefinition(column, diagnostics);
    }

    /// <summary>
    /// 提供 CREATE TABLE 闭括号后的方言特定尾缀（例如 MySQL 的 ENGINE 与表注释）。
    /// </summary>
    /// <param name="table">物理表定义。</param>
    /// <returns>包含右括号及可选尾缀的字符串。</returns>
    protected virtual string BuildTableSuffix(Table table)
    {
        return ")";
    }

    /// <summary>
    /// 生成单条物理索引创建语句，保留唯一性标记和列排序方向（ASC/DESC）。
    /// </summary>
    /// <param name="table">所属物理表。</param>
    /// <param name="index">物理索引定义。</param>
    /// <returns>CREATE INDEX 语句；无有效列时返回 <c>null</c>。</returns>
    protected virtual string? BuildCreateIndexSql(Table table, TableIndex index)
    {
        List<string> columnParts = [];
        foreach (IndexColumn idxCol in index.Columns)
        {
            Column? col = table.FindColumn(idxCol.ColumnId);
            if (col is null)
            {
                continue;
            }

            string dir = idxCol.Direction == IndexSortDirection.Descending ? "DESC" : "ASC";
            columnParts.Add($"{QuoteIdentifier(col.Code)} {dir}");
        }

        if (columnParts.Count == 0)
        {
            return null;
        }

        string uniqueKeyword = index.IsUnique ? "UNIQUE " : string.Empty;
        string whereClause = string.IsNullOrWhiteSpace(index.FilterExpression)
            ? string.Empty
            : $" WHERE {index.FilterExpression.Trim()}";
        string indexKind = Dialect == DatabaseDialectKind.SqlServer ? "NONCLUSTERED " : "";
        string sql = $"{Keyword($"CREATE {uniqueKeyword}{indexKind}INDEX")} {QuoteIdentifier(index.Name)} {Keyword("ON")} {FormatTableName(table)} ({string.Join(", ", columnParts)}){whereClause};";
        return index.IsDisabled ? $"-- [DISABLED INDEX] {sql}" : sql;
    }

    /// <summary>
    /// 生成用于建表或追加声明的外键约束，保留复合外键列配对顺序及更新/删除引用动作。
    /// </summary>
    /// <param name="fk">外键对象。</param>
    /// <param name="parentTable">被引用父表。</param>
    /// <param name="childTable">子表。</param>
    /// <param name="diagnostics">方言诊断收集器。</param>
    /// <returns>可用于表内或表外声明的完整外键子句。</returns>
    protected virtual string? BuildForeignKeyClause(
        ForeignKey fk,
        Table parentTable,
        Table childTable,
        List<ModelDiagnostic> diagnostics)
    {
        List<string> childCols = [];
        List<string> parentCols = [];

        foreach (ForeignKeyColumnPair pair in fk.ColumnPairs)
        {
            Column? childCol = childTable.FindColumn(pair.ChildColumnId);
            Column? parentCol = parentTable.FindColumn(pair.ParentColumnId);
            if (childCol is null || parentCol is null)
            {
                continue;
            }

            childCols.Add(QuoteIdentifier(childCol.Code));
            parentCols.Add(QuoteIdentifier(parentCol.Code));
        }

        if (childCols.Count == 0)
        {
            return null;
        }

        StringBuilder sb = new();
        string constraintName = QuoteIdentifier(fk.ConstraintName);
        string foreignKeyDeclaration = Dialect == DatabaseDialectKind.SqlAnywhere
            ? $"FOREIGN KEY {constraintName}"
            : $"{Keyword("CONSTRAINT")} {constraintName} {Keyword("FOREIGN KEY")}";
        sb.Append($"{foreignKeyDeclaration} ({string.Join(", ", childCols)}) ");
        sb.Append($"{Keyword("REFERENCES")} {FormatTableName(parentTable)} ({string.Join(", ", parentCols)})");

        string? updateClause = FormatReferentialAction(fk.UpdateAction, "UPDATE", fk, diagnostics);
        string? deleteClause = FormatReferentialAction(fk.DeleteAction, "DELETE", fk, diagnostics);
        if (!string.IsNullOrWhiteSpace(updateClause))
        {
            sb.Append(' ').Append(updateClause);
        }

        if (!string.IsNullOrWhiteSpace(deleteClause))
        {
            sb.Append(' ').Append(deleteClause);
        }

        return sb.ToString();
    }

    /// <summary>
    /// 将引用完整性动作映射为目标方言的 SQL 子句。
    /// </summary>
    /// <param name="action">引用动作枚举。</param>
    /// <param name="eventName">事件名（UPDATE 或 DELETE）。</param>
    /// <param name="fk">关联外键对象。</param>
    /// <param name="diagnostics">诊断收集器。</param>
    /// <returns>格式化的 ON UPDATE/DELETE 子句。</returns>
    protected virtual string? FormatReferentialAction(
        ReferentialAction action,
        string eventName,
        ForeignKey fk,
        List<ModelDiagnostic> diagnostics)
    {
        return action switch
        {
            ReferentialAction.Cascade => $"ON {eventName} CASCADE",
            ReferentialAction.SetNull => $"ON {eventName} SET NULL",
            ReferentialAction.SetDefault => $"ON {eventName} SET DEFAULT",
            ReferentialAction.Restrict => $"ON {eventName} RESTRICT",
            _ => $"ON {eventName} NO ACTION"
        };
    }

    /// <summary>
    /// 生成数据库视图创建语句（默认标准 CREATE VIEW 语法，子类可按方言覆写）。
    /// </summary>
    /// <param name="view">物理视图定义。</param>
    /// <returns>CREATE VIEW SQL 语句。</returns>
    protected virtual string? BuildCreateViewSql(DatabaseView view)
    {
        if (string.IsNullOrWhiteSpace(view.Code) || string.IsNullOrWhiteSpace(view.SqlQuery))
        {
            return null;
        }

        string viewName = string.IsNullOrWhiteSpace(view.Schema)
            ? QuoteIdentifier(view.Code)
            : $"{QuoteIdentifier(view.Schema)}.{QuoteIdentifier(view.Code)}";
        return $"CREATE VIEW {viewName} AS\n{view.SqlQuery.Trim().TrimEnd(';')};";
    }

    /// <summary>
    /// 生成物理表触发器创建语句（默认模板语法，各具体方言可按需覆写）。
    /// </summary>
    /// <param name="trigger">触发器定义。</param>
    /// <param name="ownerTable">附着目标表。</param>
    /// <returns>CREATE TRIGGER SQL 语句。</returns>
    protected virtual string? BuildCreateTriggerSql(DatabaseTrigger trigger, Table ownerTable)
    {
        if (string.IsNullOrWhiteSpace(trigger.Name))
        {
            return null;
        }

        return $"CREATE TRIGGER {QuoteIdentifier(trigger.Name)} ON {FormatTableName(ownerTable)}\n{trigger.Timing} {trigger.Event}\nAS\nBEGIN\n    {trigger.BodySql.Trim()}\nEND;";
    }

    /// <summary>
    /// 生成存储过程创建语句（默认模板语法，各具体方言可按需覆写）。
    /// </summary>
    /// <param name="procedure">存储过程定义。</param>
    /// <returns>CREATE PROCEDURE SQL 语句。</returns>
    protected virtual string? BuildCreateProcedureSql(StoredProcedure procedure)
    {
        // 宏依赖源文件 DBMS 资源。完整的普通 SQL 定义可直接输出。
        if (procedure.NativeDefinition is { } definition)
            return string.IsNullOrWhiteSpace(definition) || System.Text.RegularExpressions.Regex.IsMatch(definition, "%[A-Z_][A-Z_0-9.]*%")
                ? null : definition;

        if (string.IsNullOrWhiteSpace(procedure.Name))
        {
            return null;
        }

        string procName = string.IsNullOrWhiteSpace(procedure.Schema)
            ? QuoteIdentifier(procedure.Name)
            : $"{QuoteIdentifier(procedure.Schema)}.{QuoteIdentifier(procedure.Name)}";
        string args = string.IsNullOrWhiteSpace(procedure.ParametersSignature) ? string.Empty : $" ({procedure.ParametersSignature})";
        return $"CREATE PROCEDURE {procName}{args}\nAS\nBEGIN\n    {procedure.BodySql.Trim()}\nEND;";
    }

    /// <summary>
    /// 为表及表内列生成独立的元数据注释语句。
    /// </summary>
    /// <param name="table">物理表对象。</param>
    /// <returns>注释语句序列。</returns>
    protected virtual IEnumerable<DdlStatement> BuildCommentStatements(Table table)
    {
        return [];
    }

    /// <summary>
    /// 对 SQL 字符串字面量中的单引号进行双写转义，防止注释文本破坏脚本语法。
    /// </summary>
    /// <param name="text">原始文本。</param>
    /// <returns>安全转义后的文本。</returns>
    protected static string EscapeSqlLiteral(string text)
    {
        return text.Replace("'", "''", StringComparison.Ordinal);
    }

    /// <summary>
    /// 将所有有序语句按阶段分节拼接为可直接审阅、复制和执行的完整 DDL 脚本。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <param name="statements">有序语句列表。</param>
    /// <returns>带阶段头注释的完整 SQL 脚本。</returns>
    protected virtual string AssembleFullScript(ModelDocument document, List<DdlStatement> statements)
    {
        StringBuilder sb = new();
        sb.AppendLine($"-- ============================================================");
        sb.AppendLine($"-- 模型名称: {document.DisplayName}");
        sb.AppendLine($"-- 目标方言: {Dialect} ({document.TargetDialectVersion})");
        sb.AppendLine(Dialect == DatabaseDialectKind.Sqlite
            ? "-- 生成策略: SQLite 表内定义外键，再创建索引"
            : "-- 生成策略: 确定性有序输出（架构 → 表与键 → 索引 → 延迟外键 → 注释）");
        sb.AppendLine($"-- ============================================================");
        sb.AppendLine();

        string? lastCategory = null;
        foreach (DdlStatement statement in statements)
        {
            if (!string.Equals(lastCategory, statement.Category, StringComparison.Ordinal))
            {
                if (lastCategory is not null)
                {
                    sb.AppendLine();
                }

                sb.AppendLine($"-- ---------- 阶段: {statement.Category} ----------");
                lastCategory = statement.Category;
            }

            sb.AppendLine(statement.Sql);
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd() + Environment.NewLine;
    }
}
