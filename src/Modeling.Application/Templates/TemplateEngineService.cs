using System.Text;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;

namespace Modeling.Application.Templates;

/// <summary>
/// GTL 风格轻量级自定义模板求值引擎，支持多层嵌套 <c>.foreach_item(Tables)</c> / <c>.foreach_item(Columns)</c>
/// 及 <c>%ModelName%</c>、<c>%Dialect%</c>、<c>%Code%</c>、<c>%Name%</c>、<c>%Schema%</c>、<c>%DataType%</c>、<c>%Nullable%</c>、<c>%Comment%</c> 变量展开。
/// </summary>
public sealed class TemplateEngineService : ITemplateEngineService
{
    /// <summary>初始化 GTL 模板引擎实例。</summary>
    public TemplateEngineService()
    {
    }

    /// <summary>
    /// 展开给定 GTL 模板中的全局模型变量及表/列嵌套循环。
    /// </summary>
    /// <param name="document">源模型文档。</param>
    /// <param name="templateBody">模板正文。</param>
    /// <returns>生成的输出文本。</returns>
    public string Evaluate(ModelDocument document, string templateBody)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(templateBody))
        {
            return string.Empty;
        }

        string rendered = templateBody
            .Replace("%ModelName%", document.DisplayName, StringComparison.OrdinalIgnoreCase)
            .Replace("%Dialect%", document.TargetDialect.ToString(), StringComparison.OrdinalIgnoreCase)
            .Replace("%DialectVersion%", document.TargetDialectVersion, StringComparison.OrdinalIgnoreCase)
            .Replace("%TableCount%", document.Tables.Count.ToString(), StringComparison.OrdinalIgnoreCase);

        rendered = ExpandBalancedForeach(rendered, ".foreach_item(Tables)", tableBlock =>
        {
            StringBuilder tableSb = new();
            foreach (Table table in document.Tables)
            {
                string expandedCols = ExpandBalancedForeach(tableBlock, ".foreach_item(Columns)", colBlock =>
                {
                    StringBuilder colSb = new();
                    foreach (Column col in table.Columns)
                    {
                        colSb.Append(colBlock
                            .Replace("%ColCode%", col.Code, StringComparison.OrdinalIgnoreCase)
                            .Replace("%ColName%", col.DisplayName, StringComparison.OrdinalIgnoreCase)
                            .Replace("%DataType%", col.DialectTypeOverride ?? col.LogicalType.ToString(), StringComparison.OrdinalIgnoreCase)
                            .Replace("%Nullable%", col.IsNullable ? "NULL" : "NOT NULL", StringComparison.OrdinalIgnoreCase)
                            .Replace("%IsPk%", table.IsPrimaryKeyColumn(col.Id) ? "PK" : string.Empty, StringComparison.OrdinalIgnoreCase)
                            .Replace("%ColComment%", col.Comment, StringComparison.OrdinalIgnoreCase));
                    }

                    return colSb.ToString();
                });

                tableSb.Append(expandedCols
                    .Replace("%Code%", table.Code, StringComparison.OrdinalIgnoreCase)
                    .Replace("%Name%", table.DisplayName, StringComparison.OrdinalIgnoreCase)
                    .Replace("%Schema%", table.Schema, StringComparison.OrdinalIgnoreCase)
                    .Replace("%QualifiedCode%", table.GetQualifiedCode(), StringComparison.OrdinalIgnoreCase)
                    .Replace("%Comment%", table.Comment, StringComparison.OrdinalIgnoreCase));
            }

            return tableSb.ToString();
        });

        return rendered.Trim();
    }

    /// <summary>
    /// 按括号嵌套深度平衡扫描并展开指定 <c>.foreach_item(...)</c> 到其配对 <c>.next()</c> 之间的模板体，支持多层嵌套循环。
    /// </summary>
    /// <param name="input">源模板文本。</param>
    /// <param name="openTag">起始循环标签。</param>
    /// <param name="expander">内层模板体展开委托。</param>
    /// <returns>展开后的结果文本。</returns>
    private static string ExpandBalancedForeach(string input, string openTag, Func<string, string> expander)
    {
        const string genericOpen = ".foreach_item(";
        const string closeTag = ".next()";
        StringBuilder output = new();
        int cursor = 0;

        while (cursor < input.Length)
        {
            int start = input.IndexOf(openTag, cursor, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                output.Append(input, cursor, input.Length - cursor);
                break;
            }

            output.Append(input, cursor, start - cursor);
            int bodyStart = start + openTag.Length;
            int scan = bodyStart;
            int depth = 1;

            while (scan < input.Length && depth > 0)
            {
                int nextOpen = input.IndexOf(genericOpen, scan, StringComparison.OrdinalIgnoreCase);
                int nextClose = input.IndexOf(closeTag, scan, StringComparison.OrdinalIgnoreCase);
                if (nextClose < 0)
                {
                    break;
                }

                if (nextOpen >= 0 && nextOpen < nextClose)
                {
                    depth++;
                    scan = nextOpen + genericOpen.Length;
                }
                else
                {
                    depth--;
                    if (depth == 0)
                    {
                        string inner = input[bodyStart..nextClose];
                        output.Append(expander(inner));
                        cursor = nextClose + closeTag.Length;
                        break;
                    }

                    scan = nextClose + closeTag.Length;
                }
            }

            if (depth > 0)
            {
                output.Append(input, start, input.Length - start);
                break;
            }
        }

        return output.ToString();
    }
}
