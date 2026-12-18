using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Transform;

/// <summary>物理模型生成时需要补入的审计时间列。代码为空引用表示不生成该列。</summary>
/// <param name="CreatedCode">由写入方在创建记录时赋值的日期时间列代码。</param>
/// <param name="UpdatedCode">由写入方在修改记录时赋值的日期时间列代码。</param>
/// <param name="CustomFields">此次生成时追加的其它审计字段。</param>
public sealed record PhysicalAuditColumnOptions(string? CreatedCode, string? UpdatedCode, IReadOnlyList<PhysicalAuditField>? CustomFields = null)
{
    /// <summary>日期快捷项和自定义项共同参与验证、字段生成以及同名保护。</summary>
    private IEnumerable<PhysicalAuditField> SelectedFields()
    {
        if (CreatedCode is not null)
            yield return new("创建日期", CreatedCode, LogicalDataType.DateTime, false);
        if (UpdatedCode is not null)
            yield return new("最后修改日期", UpdatedCode, LogicalDataType.DateTime, true);
        if (CustomFields is not null)
            foreach (var field in CustomFields) yield return field;
    }

    /// <summary>校验勾选项的代码，避免两个不同含义的时间共用一列。</summary>
    public string? Validate()
    {
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in SelectedFields())
        {
            if (string.IsNullOrWhiteSpace(field.Name)) return "请填写自定义审计字段的名称。";
            if (string.IsNullOrWhiteSpace(field.Code)) return $"请填写“{field.Name}”的字段代码。";
            if (!codes.Add(field.Code.Trim())) return $"审计字段代码“{field.Code.Trim()}”重复。";
            if (!Enum.IsDefined(field.Type)) return $"“{field.Name}”的数据类型无效。";
            if (field.Length is not null && (field.Length <= 0 || field.Type is not (LogicalDataType.Char or LogicalDataType.VarChar or LogicalDataType.NVarChar or LogicalDataType.Binary or LogicalDataType.Text)))
                return $"“{field.Name}”的类型不支持此长度。";
            if (field.Precision <= 0 || field.Scale < 0 || field.Scale > field.Precision)
                return $"“{field.Name}”的精度或小数位无效。";
        }
        return null;
    }

    /// <summary>在已完成关系迁移及继承转换的表上补齐缺少的列，保留已有同名列的类型、约束和标识。</summary>
    public void ApplyTo(Table table, DatabaseDialectKind dialect)
    {
        foreach (var field in SelectedFields())
        {
            string normalized = field.Code.Trim();
            if (table.Columns.Any(c => string.Equals(c.Code, normalized, StringComparison.OrdinalIgnoreCase))) continue;
            var column = new Column
            {
                Code = normalized, DisplayName = field.Name.Trim(), LogicalType = field.Type,
                IsNullable = field.IsNullable, Comment = field.Comment
            };
            int? length = field.Length ?? (field.Type is LogicalDataType.Char or LogicalDataType.NVarChar or LogicalDataType.VarChar ? 64 : (int?)null);
            column.ApplyStandardType(field.Type, field.RawDataType, length, field.Precision, field.Scale, dialect);
            table.Columns.Add(column);
        }
    }
}
