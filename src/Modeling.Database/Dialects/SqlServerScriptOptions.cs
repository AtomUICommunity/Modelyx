using System.Text;
using Modeling.Application.Contracts;
using Modeling.Application.Validation;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Database.Dialects;

/// <summary>SQL Server 文件和预览的可选格式，不影响数据库连接执行的语句。</summary>
public sealed class SqlServerScriptOptions
{
    public bool LowerCase { get; set; } = true;
    public bool AlignColumns { get; set; } = true;
    public bool BatchSeparator { get; set; } = true;
    public bool SectionHeaders { get; set; } = true;
    public bool QuoteAll { get; set; }
    public bool IncludeDbo { get; set; } = true;
    public bool TableComments { get; set; } = true;
    public bool ColumnComments { get; set; } = true;
    public bool IncludeKeys { get; set; } = true;
    public bool IncludeChecks { get; set; } = true;
    public bool IncludeIndexes { get; set; } = true;
    public bool IncludeForeignKeys { get; set; } = true;
    public bool IncludeTriggers { get; set; } = true;
    /// <summary>按对象类别裁剪临时生成副本，不更改原模型。</summary>
    public void FilterSnapshot(ModelDocument source)
    {
        if (source.TargetDialect != Modeling.Domain.Shared.DatabaseDialectKind.SqlServer) return;
        if (!IncludeForeignKeys || !IncludeKeys) source.ForeignKeys.Clear();
        if (!IncludeTriggers) source.Triggers.Clear();
        foreach (var table in source.Tables)
        {
            if (!IncludeKeys) table.Keys.Clear();
            table.Indexes.RemoveAll(index => index.LinkedKeyId != null ? !IncludeKeys : !IncludeIndexes);
            if (!IncludeChecks)
            {
                table.CheckConstraints.Clear();
                foreach (var column in table.Columns) column.CheckExpression = null;
            }
        }
    }

    public SqlServerScriptOptions Copy() => (SqlServerScriptOptions)MemberwiseClone();
}

public sealed partial class SqlServerDdlGenerator
{
    private readonly SqlServerScriptOptions? _format;
    private int _nameWidth;
    private int _typeWidth;

    internal SqlServerDdlGenerator(IModelValidator validator, SqlServerScriptOptions format) : this(validator)
        => _format = format;

    protected override string Keyword(string text) => _format?.LowerCase == true ? text.ToLowerInvariant() : text;

    protected override string FormatTableName(Table table) =>
        _format?.IncludeDbo == false && table.Schema.Equals("dbo", StringComparison.OrdinalIgnoreCase)
            ? QuoteIdentifier(table.Code) : base.FormatTableName(table);

    protected override string BuildCreateTableSql(Table table, List<ModelDiagnostic> diagnostics, IReadOnlyList<string>? inlineConstraints = null)
    {
        _nameWidth = _typeWidth = 0;
        if (_format?.AlignColumns == true && table.Columns.Count > 0)
        {
            _nameWidth = Math.Max(20, table.Columns.Max(c => QuoteIdentifier(c.Code).Length));
            _typeWidth = Math.Max(20, table.Columns.Max(c => MapColumnDataType(c, []).Length));
        }
        return base.BuildCreateTableSql(table, diagnostics, inlineConstraints);
    }

    protected override string AssembleFullScript(ModelDocument document, List<DdlStatement> statements)
    {
        if (_format == null) return base.AssembleFullScript(document, statements);
        var tables = document.Tables.ToDictionary(t => t.Id);
        var parts = statements.Where(s => s.Category is "Comment" or "Index").ToLookup(s => s.TargetObjectId);
        var result = new StringBuilder();
        void Write(DdlStatement statement, string? label = null)
        {
            if (label != null && _format.SectionHeaders)
            {
                label = label.ReplaceLineEndings(" ").Replace("*/", "* /").Replace("/*", "/ *");
                string line = "/*" + new string('=', Math.Max(62, label.Length + 2)) + "*/";
                result.AppendLine(line).Append("/* ").Append(label.PadRight(line.Length - 6)).AppendLine(" */").AppendLine(line);
            }
            result.AppendLine(statement.Sql.TrimEnd());
            if (_format.BatchSeparator) result.AppendLine(Keyword("GO"));
            result.AppendLine();
        }
        foreach (var statement in statements)
        {
            if (statement.Category is "Comment" or "Index") continue;
            if (statement.Category == "Table" && statement.TargetObjectId is { } id && tables.TryGetValue(id, out var table))
            {
                Write(statement, $"Table: {table.Code}");
                foreach (var part in parts[id].OrderBy(p => p.Category == "Index"))
                    Write(part, part.Category == "Index" ? $"Index: {part.ObjectName}" : null);
            }
            else Write(statement);
        }
        return result.ToString();
    }
}
