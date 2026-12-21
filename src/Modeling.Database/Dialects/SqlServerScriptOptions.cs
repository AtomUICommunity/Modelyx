using System.Text;
using Modeling.Application.Contracts;
using Modeling.Application.Validation;
using Modeling.Domain.Documents;

namespace Modeling.Database.Dialects;

/// <summary>SQL Server 文件和预览的可选格式，不影响数据库连接执行的语句。</summary>
public sealed class SqlServerScriptOptions
{
    public bool LowerCase { get; set; } = true;
    public bool AlignColumns { get; set; } = true;
    public bool BatchSeparator { get; set; } = true;
    public bool SectionHeaders { get; set; } = true;
    public bool QuoteAll { get; set; }
    /// <summary>显式输出 dbo 前缀。默认省略，由执行脚本的数据库用户决定默认架构，其他架构始终保留。</summary>
    public bool IncludeDbo { get; set; }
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

    internal SqlServerDdlGenerator(IModelValidator validator, SqlServerScriptOptions format) : this(validator)
        => _format = format;

    protected override string Keyword(string text) => _format?.LowerCase == true ? text.ToLowerInvariant() : text;

    /// <summary>判断文件和预览中的对象是否使用执行用户的默认架构。直接执行计划沿用模型的限定名。</summary>
    /// <param name="schema">模型中的架构名，可为空。</param>
    /// <returns>脚本未指定架构或选择省略 dbo 时返回 true。</returns>
    private bool UsesConnectionSchema(string? schema) =>
        _format != null && (string.IsNullOrWhiteSpace(schema) ||
            !_format.IncludeDbo && string.Equals(schema, "dbo", StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc/>
    protected override string FormatQualifiedName(string? schema, string name) =>
        base.FormatQualifiedName(UsesConnectionSchema(schema) ? null : schema, name);

    /// <summary>文件与预览采用三空格缩进，直接执行的计划保留原格式。</summary>
    protected override string TableItemIndent => _format == null ? base.TableItemIndent : "   ";

    protected override string AssembleFullScript(ModelDocument document, List<DdlStatement> statements)
    {
        if (_format == null) return base.AssembleFullScript(document, statements);
        var tables = document.Tables.ToDictionary(t => t.Id);
        var parts = statements.Where(s => s.Category is "Comment" or "Index").ToLookup(s => s.TargetObjectId);
        var result = new StringBuilder();
        string declaration = SchemaDeclaration;
        bool schemaDeclared = false;
        void Write(DdlStatement statement, string? label = null)
        {
            if (result.Length > 0) result.AppendLine();
            if (label != null && _format.SectionHeaders)
            {
                label = label.ReplaceLineEndings(" ").Replace("*/", "* /").Replace("/*", "/ *");
                string line = "/*" + new string('=', Math.Max(62, label.Length + 2)) + "*/";
                result.AppendLine(line).Append("/* ").Append(label.PadRight(line.Length - 6)).AppendLine(" */").AppendLine(line);
            }
            // 每条描述都可单独运行。关闭 GO 时所有描述共用一个批次，只能声明一次架构变量。
            string sql = statement.Sql.TrimEnd();
            // GO 已分隔自动生成的建表批次，保留自定义 SQL 内的分号。
            if (_format.BatchSeparator && statement.Category == "Table" && sql.EndsWith(';'))
                sql = sql[..^1];
            if (!_format.BatchSeparator && statement.Category == "Comment" && sql.StartsWith(declaration, StringComparison.Ordinal))
            {
                if (schemaDeclared) sql = sql[declaration.Length..];
                schemaDeclared = true;
            }
            result.AppendLine(sql);
            if (_format.BatchSeparator) result.AppendLine(Keyword("GO"));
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
        return result.ToString().ReplaceLineEndings("\r\n");
    }
}
