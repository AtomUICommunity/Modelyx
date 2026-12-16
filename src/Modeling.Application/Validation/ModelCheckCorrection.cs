using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;

namespace Modeling.Application.Validation;

/// <summary>实现 已有明确自动处理方式的检查项；只修改传入的可撤销工作副本。</summary>
public static class ModelCheckCorrection
{
    /// <summary>可自动处理重复表、列代码以及未指定任何列的索引。</summary>
    public static bool Supports(string code) => code is "MDL003" or "MDL006" or "MDL017";

    /// <summary>更正当前工作副本中实际违反规则的对象，返回已处理数量。调用方提供针对当前快照重新校验过的结果。</summary>
    public static int Apply(ModelDocument document, IReadOnlyList<ModelDiagnostic> problems)
    {
        int count = 0;
        foreach (var item in problems)
        {
            if (item.TargetObjectId is not { } id) continue;
            if (item.Code == "MDL003" && document.FindTable(id) is { } table)
            {
                string prefix = string.IsNullOrWhiteSpace(table.Schema) ? "" : table.Schema + ".";
                table.Code = UniqueCode(table.Code, document.Tables.Select(t => t.GetQualifiedCode()), prefix);
                count++;
            }
            else if (item.Code == "MDL006" && document.Tables.FirstOrDefault(t => t.FindColumn(id) is not null) is { } owner)
            {
                var column = owner.FindColumn(id)!;
                column.Code = UniqueCode(column.Code, owner.Columns.Select(c => c.Code), "");
                count++;
            }
            else if (item.Code == "MDL017")
            {
                foreach (var t in document.Tables) count += t.Indexes.RemoveAll(i => i.Id == id && i.Columns.Count == 0);
            }
        }
        return count;
    }

    /// <summary>保留原标识符并追加最小可用数字，按校验器的大小写规则避开已有名称。</summary>
    private static string UniqueCode(string code, IEnumerable<string> usedCodes, string prefix)
    {
        var used = usedCodes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        int suffix = 1;
        while (used.Contains($"{prefix}{code}{suffix}")) suffix++;
        return $"{code}{suffix}";
    }
}
