using System.Text.RegularExpressions;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Validation;

/// <summary>
/// 物理与逻辑数据模型校验器，负责检查标识符规范、类型参数边界、键唯一性、外键配对与循环依赖以及图纸符号引用完整性。
/// </summary>
public sealed partial class ModelValidator : IModelValidator
{
    /// <summary>
    /// 初始化模型校验器实例。
    /// </summary>
    public ModelValidator()
    {
    }

    /// <summary>
    /// 对指定模型文档执行全量校验，输出错误、警告与提示信息。
    /// </summary>
    /// <param name="document">待校验的模型文档。</param>
    /// <returns>按严重程度降序排列的诊断列表。</returns>
    public IReadOnlyList<ModelDiagnostic> Validate(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        List<ModelDiagnostic> diagnostics = [];
        Dictionary<string, Table> tableMap = new(StringComparer.Ordinal);
        HashSet<string> seenQualifiedTableCodes = new(StringComparer.OrdinalIgnoreCase);

        foreach (Table table in document.Tables)
        {
            ValidateTable(table, document.TargetDialect, tableMap, seenQualifiedTableCodes, diagnostics);
        }

        ValidateForeignKeys(document, tableMap, diagnostics);
        DetectForeignKeyCycles(document, tableMap, diagnostics);
        ValidateDiagrams(document, tableMap, diagnostics);
        ValidateConceptualModel(document, diagnostics);
        ValidateBpmModel(document, diagnostics);
        ValidateOomModel(document, diagnostics);
        ValidatePdmProgrammability(document, tableMap, diagnostics);

        return diagnostics
            .OrderByDescending(item => item.Severity)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 校验单张物理表的标识符、列定义、候选键与物理索引规则。
    /// </summary>
    /// <param name="table">待校验的物理表。</param>
    /// <param name="dialect">用于解释列类型限制的目标方言。</param>
    /// <param name="tableMap">用于快速索引已扫描表的字典。</param>
    /// <param name="seenQualifiedTableCodes">已出现的架构限定表名集合，用于重名检测。</param>
    /// <param name="diagnostics">诊断收集列表。</param>
    private static void ValidateTable(
        Table table,
        DatabaseDialectKind dialect,
        Dictionary<string, Table> tableMap,
        HashSet<string> seenQualifiedTableCodes,
        List<ModelDiagnostic> diagnostics)
    {
        tableMap[table.Id] = table;
        string qualifiedCode = table.GetQualifiedCode();

        if (string.IsNullOrWhiteSpace(table.Code))
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL001",
                DiagnosticSeverity.Error,
                $"表“{table.DisplayName}”缺少数据库标识符（Code）。",
                table.Id,
                table.DisplayName,
                "请为该表设置合法的物理表标识符。"));
        }
        else
        {
            if (!IdentifierPattern().IsMatch(table.Code))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL002",
                    DiagnosticSeverity.Warning,
                    $"表标识符“{table.Code}”包含非常规字符，跨方言生成时将强制使用定界符转义。",
                    table.Id,
                    qualifiedCode,
                    "建议使用字母或下划线开头的 ASCII 标识符。"));
            }

            if (!seenQualifiedTableCodes.Add(qualifiedCode))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL003",
                    DiagnosticSeverity.Error,
                    $"架构限定表名“{qualifiedCode}”在模型中重复出现。",
                    table.Id,
                    qualifiedCode,
                    "请修改表标识符或将其划分到不同架构中。"));
            }
        }

        if (table.Columns.Count == 0)
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL004",
                DiagnosticSeverity.Warning,
                $"表“{qualifiedCode}”尚未定义任何列。",
                table.Id,
                qualifiedCode,
                "至少添加一个列后方可生成有效的 CREATE TABLE 语句。"));
        }

        HashSet<string> seenColumnCodes = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Column> columnMap = new(StringComparer.Ordinal);

        foreach (Column column in table.Columns)
        {
            columnMap[column.Id] = column;
            ValidateColumn(table, column, dialect, seenColumnCodes, diagnostics);
        }

        if (table.Columns.Count(column => column.IsIdentity) > 1)
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL034", DiagnosticSeverity.Error, $"表“{qualifiedCode}”包含多个自增列。",
                table.Id, qualifiedCode, "请在列属性中仅保留一个自增列。"));
        }

        // 校验主键与唯一约束
        int primaryKeyCount = table.Keys.Count(key => key.IsPrimary);
        if (primaryKeyCount == 0)
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL010",
                DiagnosticSeverity.Info,
                $"表“{qualifiedCode}”未定义主键约束。",
                table.Id,
                qualifiedCode,
                "建议为业务表设置主键以便被外键引用及提升查询性能。"));
        }
        else if (primaryKeyCount > 1)
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL011",
                DiagnosticSeverity.Error,
                $"表“{qualifiedCode}”定义了多个主键约束（共 {primaryKeyCount} 个）。",
                table.Id,
                qualifiedCode,
                "一张物理表最多允许拥有一个主键，请将多余键改为唯一约束。"));
        }

        HashSet<string> seenKeyNames = new(StringComparer.OrdinalIgnoreCase);
        // 按列集合比较包含关系。等价的键优先保留主键，其次保留模型中的第一项。
        var orderedKeys = table.Keys.Where(key => key.ColumnIds.Count > 0)
            .OrderBy(key => key.ColumnIds.Count)
            .ThenByDescending(key => key.IsPrimary)
            .ToList();
        List<TableKey> checkedKeys = [];
        foreach (TableKey key in orderedKeys)
        {
            TableKey? contained = checkedKeys.FirstOrDefault(other => other.ColumnIds.All(key.ColumnIds.Contains));
            if (contained is not null)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL033", DiagnosticSeverity.Warning,
                    $"键“{key.Name}”包含同一表中键“{contained.Name}”的全部列。",
                    key.Id, $"{qualifiedCode}.{key.Name}", "请检查两个键的列集合，移除多余的键。"));
            }
            checkedKeys.Add(key);
        }

        foreach (TableKey key in table.Keys)
        {
            if (!string.IsNullOrWhiteSpace(key.Name) && !seenKeyNames.Add(key.Name))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL032", DiagnosticSeverity.Error, $"表“{qualifiedCode}”中存在同名键“{key.Name}”。",
                    key.Id, $"{qualifiedCode}.{key.Name}", "请在键属性中修改重复的名称。"));
            }

            if (key.ColumnIds.Count == 0)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL012",
                    DiagnosticSeverity.Error,
                    $"表“{qualifiedCode}”的键约束“{key.Name}”未包含任何列。",
                    key.Id,
                    $"{qualifiedCode}.{key.Name}",
                    "请至少选择一个列加入键约束，或删除空约束。"));
                continue;
            }

            foreach (string columnId in key.ColumnIds)
            {
                if (!columnMap.TryGetValue(columnId, out Column? keyColumn))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL013",
                        DiagnosticSeverity.Error,
                        $"表“{qualifiedCode}”的键约束“{key.Name}”引用了不存在的列标识（{columnId}）。",
                        key.Id,
                        $"{qualifiedCode}.{key.Name}",
                        "请重新选择有效列以修复悬空键引用。"));
                }
                else if (key.IsPrimary && keyColumn.IsNullable)
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL014",
                        DiagnosticSeverity.Error,
                        $"主键列“{qualifiedCode}.{keyColumn.Code}”不允许设置为可空（NULL）。",
                        keyColumn.Id,
                        $"{qualifiedCode}.{keyColumn.Code}",
                        "请将所有主键列标记为不可空（NOT NULL）。"));
                }
            }
        }

        // 校验物理索引
        HashSet<string> seenIndexNames = new(StringComparer.OrdinalIgnoreCase);
        List<TableIndex> checkedIndexes = [];
        foreach (TableIndex index in table.Indexes)
        {
            if (string.IsNullOrWhiteSpace(index.Name))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL015",
                    DiagnosticSeverity.Error,
                    $"表“{qualifiedCode}”存在未命名的物理索引。",
                    index.Id,
                    qualifiedCode,
                    "请为物理索引指定唯一名称。"));
            }
            else if (!seenIndexNames.Add(index.Name))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL016",
                    DiagnosticSeverity.Error,
                    $"表“{qualifiedCode}”存在重名物理索引“{index.Name}”。",
                    index.Id,
                    $"{qualifiedCode}.{index.Name}",
                    "请重命名重复的物理索引。"));
            }

            if (index.Columns.Count == 0)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL017",
                    DiagnosticSeverity.Error,
                    $"表“{qualifiedCode}”的物理索引“{index.Name}”未包含任何索引列。",
                    index.Id,
                    $"{qualifiedCode}.{index.Name}",
                    "请为索引至少添加一列并指定排序方向。"));
            }
            else
            {
                // 唯一性、列顺序、排序方向、过滤条件均有实际语义，只有定义相同才报告重复。
                TableIndex? duplicate = checkedIndexes.FirstOrDefault(other =>
                    other.IsUnique == index.IsUnique
                    && string.Equals(other.FilterExpression?.Trim() ?? "", index.FilterExpression?.Trim() ?? "", StringComparison.Ordinal)
                    && other.Columns.Select(c => (c.ColumnId, c.Direction))
                        .SequenceEqual(index.Columns.Select(c => (c.ColumnId, c.Direction))));
                if (duplicate is not null)
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL035", DiagnosticSeverity.Warning,
                        $"索引“{index.Name}”与“{duplicate.Name}”在表“{qualifiedCode}”中的定义相同。",
                        index.Id, $"{qualifiedCode}.{index.Name}", "请移除一个重复索引，或修改其定义。"));
                }
                checkedIndexes.Add(index);

                foreach (IndexColumn indexColumn in index.Columns)
                {
                    if (!columnMap.ContainsKey(indexColumn.ColumnId))
                    {
                        diagnostics.Add(new ModelDiagnostic(
                            "MDL018",
                            DiagnosticSeverity.Error,
                            $"物理索引“{qualifiedCode}.{index.Name}”引用了不存在的列标识（{indexColumn.ColumnId}）。",
                            index.Id,
                            $"{qualifiedCode}.{index.Name}",
                            "请移除无效索引列并重新绑定。"));
                    }
                }
            }
        }
    }

    /// <summary>
    /// 校验单个列的标识符唯一性以及长度、精度、小数位是否符合逻辑类型约束。
    /// </summary>
    /// <param name="table">列所属物理表。</param>
    /// <param name="column">待校验的列对象。</param>
    /// <param name="dialect">用于校验小数参数和自增类型的目标方言。</param>
    /// <param name="seenColumnCodes">表内已出现的列标识符集合。</param>
    /// <param name="diagnostics">诊断收集列表。</param>
    private static void ValidateColumn(
        Table table,
        Column column,
        DatabaseDialectKind dialect,
        HashSet<string> seenColumnCodes,
        List<ModelDiagnostic> diagnostics)
    {
        string location = $"{table.GetQualifiedCode()}.{column.Code}";
        bool sqlAnywhere = dialect == DatabaseDialectKind.SqlAnywhere;

        if (string.IsNullOrWhiteSpace(column.Code))
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL005",
                DiagnosticSeverity.Error,
                $"表“{table.GetQualifiedCode()}”中的列“{column.DisplayName}”缺少列标识符（Code）。",
                column.Id,
                $"{table.GetQualifiedCode()}.{column.DisplayName}",
                "请补充合法的列标识符。"));
        }
        else if (!seenColumnCodes.Add(column.Code))
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL006",
                DiagnosticSeverity.Error,
                $"表“{table.GetQualifiedCode()}”内存在重复列名“{column.Code}”。",
                column.Id,
                location,
                "请确保同一张表内所有列标识符唯一。"));
        }

        // 按逻辑数据类型校验长度、精度和小数位合法性
        switch (column.LogicalType)
        {
            case LogicalDataType.VarChar:
            case LogicalDataType.NVarChar:
            case LogicalDataType.Char:
            case LogicalDataType.Binary:
                if (column.Length is <= 0)
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL007",
                        DiagnosticSeverity.Error,
                        $"列“{location}”的长度必须为正整数（当前值：{column.Length}）。",
                        column.Id,
                        location,
                        "请将长度调整为正整数（或留空使用方言默认长度）。"));
                }
                break;

            case LogicalDataType.Decimal:
                int precision = column.Precision ?? (sqlAnywhere ? 30 : 18);
                int maxPrecision = sqlAnywhere ? 127 : 38;
                int scale = dialect == DatabaseDialectKind.SqlServer ? column.EffectiveScale :
                    column.Scale ?? (sqlAnywhere ? (column.Precision is null && !column.IsIdentity ? 6 : 0) : 2);
                if (precision < 1 || precision > maxPrecision)
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL008",
                        DiagnosticSeverity.Error,
                        $"小数列“{location}”的精度（Precision={precision}）超出合法范围 1~{maxPrecision}。",
                        column.Id,
                        location,
                        $"请将精度设置在 1 至 {maxPrecision} 之间。"));
                }
                else if (scale < 0 || scale > precision)
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL009",
                        DiagnosticSeverity.Error,
                        $"小数列“{location}”的小数位（Scale={scale}）必须介于 0 与精度（{precision}）之间。",
                        column.Id,
                        location,
                        "请调整 Scale 使其不大于 Precision 且不为负数。"));
                }
                break;
        }

        bool identityTypeAccepted = column.LogicalType is LogicalDataType.Integer or LogicalDataType.BigInteger or LogicalDataType.SmallInteger
            || ((sqlAnywhere || dialect == DatabaseDialectKind.SqlServer) && column.LogicalType == LogicalDataType.Decimal && column.Scale is null or 0);
        if (column.IsIdentity && !identityTypeAccepted)
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL019",
                DiagnosticSeverity.Error,
                $"列“{location}”的逻辑类型 {column.LogicalType} 无法在目标方言中用作自增列。",
                column.Id,
                location,
                sqlAnywhere || dialect == DatabaseDialectKind.SqlServer ? "请为自增列使用整数或小数位为零的定点数。" : "仅 Integer、BigInteger 或 SmallInteger 列允许启用自增。"));
        }
    }

    /// <summary>
    /// 校验全部外键约束的父子表存在性、目标键唯一性、列配对数量与类型兼容性及引用动作约束。
    /// </summary>
    /// <param name="document">模型文档。</param>
    /// <param name="tableMap">表标识索引字典。</param>
    /// <param name="diagnostics">诊断收集列表。</param>
    private static void ValidateForeignKeys(
        ModelDocument document,
        Dictionary<string, Table> tableMap,
        List<ModelDiagnostic> diagnostics)
    {
        HashSet<string> seenConstraintNames = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> reportedIdentityColumns = new(StringComparer.Ordinal);
        bool tableScopedRole = document.TargetDialect == DatabaseDialectKind.SqlAnywhere;

        foreach (ForeignKey fk in document.ForeignKeys)
        {
            string fkLabel = string.IsNullOrWhiteSpace(fk.ConstraintName) ? fk.DisplayName : fk.ConstraintName;

            if (string.IsNullOrWhiteSpace(fk.ConstraintName))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL020",
                    DiagnosticSeverity.Error,
                    $"外键“{fk.DisplayName}”缺少约束名（ConstraintName）。",
                    fk.Id,
                    fkLabel,
                    "请为外键设置唯一的数据库约束名称。"));
            }
            else if (!seenConstraintNames.Add(tableScopedRole ? $"{fk.ChildTableId}\0{fk.ConstraintName}" : fk.ConstraintName))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL021",
                    DiagnosticSeverity.Error,
                    $"外键约束名“{fk.ConstraintName}”在{(tableScopedRole ? "同一子表" : "模型")}中重复。",
                    fk.Id,
                    fk.ConstraintName,
                    tableScopedRole ? "请确保同一子表中的外键角色名称唯一。" : "请确保所有外键约束名称全局唯一。"));
            }

            if (!tableMap.TryGetValue(fk.ParentTableId, out Table? parentTable))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL022",
                    DiagnosticSeverity.Error,
                    $"外键“{fkLabel}”引用的父表（{fk.ParentTableId}）不存在。",
                    fk.Id,
                    fkLabel,
                    "请删除该外键或重新绑定有效父表。"));
            }

            if (!tableMap.TryGetValue(fk.ChildTableId, out Table? childTable))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL023",
                    DiagnosticSeverity.Error,
                    $"外键“{fkLabel}”引用的子表（{fk.ChildTableId}）不存在。",
                    fk.Id,
                    fkLabel,
                    "请删除该外键或重新绑定有效子表。"));
            }

            // 外键目标键必须存在于父表且具备唯一性（主键、唯一约束或父表唯一索引）
            if (fk.UnmappedReference && fk.ColumnPairs.Count == 0 && string.IsNullOrEmpty(fk.TargetKeyId))
            {
                diagnostics.Add(new("MDL025", DiagnosticSeverity.Warning, $"引用“{fkLabel}”没有连接列，仅保留图纸关系，未生成外键。", fk.Id));
                continue;
            }

            TableKey? targetKey = parentTable?.Keys.FirstOrDefault(key => string.Equals(key.Id, fk.TargetKeyId, StringComparison.Ordinal));
            TableIndex? targetUniqueIndex = targetKey is null && !string.IsNullOrWhiteSpace(fk.TargetIndexId)
                ? parentTable?.Indexes.FirstOrDefault(idx => string.Equals(idx.Id, fk.TargetIndexId, StringComparison.Ordinal) && idx.IsUnique)
                : null;
            IReadOnlyList<string>? targetColumnIds = targetKey?.ColumnIds
                ?? targetUniqueIndex?.Columns.Select(c => c.ColumnId).ToList();
            string targetConstraintName = targetKey?.Name ?? targetUniqueIndex?.Name ?? string.Empty;

            if (parentTable is not null && targetColumnIds is null)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL024",
                    DiagnosticSeverity.Error,
                    $"外键“{fkLabel}”未绑定父表“{parentTable.GetQualifiedCode()}”的有效唯一键（主键、唯一约束或唯一索引）。",
                    fk.Id,
                    fkLabel,
                    "外键必须引用父表的主键、唯一约束或唯一物理索引。"));
            }

            if (fk.ColumnPairs.Count == 0)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL025",
                    DiagnosticSeverity.Error,
                    $"外键“{fkLabel}”尚未配置任何父子列配对。",
                    fk.Id,
                    fkLabel,
                    "请为外键配置与目标键顺序一致的父子列映射。"));
                continue;
            }

            if (parentTable is null || childTable is null)
            {
                continue;
            }

            if (targetColumnIds is not null && fk.ColumnPairs.Count != targetColumnIds.Count)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL026",
                    DiagnosticSeverity.Error,
                    $"外键“{fkLabel}”的列配对数量（{fk.ColumnPairs.Count}）与父表目标键“{targetConstraintName}”列数（{targetColumnIds.Count}）不一致。",
                    fk.Id,
                    fkLabel,
                    "请补齐复合外键中每一组父子列配对。"));
            }

            // 列数正确仍可能引用了错误的父列。先验证完整覆盖，再决定是否需要检查连接顺序。
            bool joinsCoverKey = targetColumnIds is not null && fk.ColumnPairs.Count == targetColumnIds.Count
                && targetColumnIds.ToHashSet(StringComparer.Ordinal).SetEquals(fk.ColumnPairs.Select(pair => pair.ParentColumnId));
            if (targetColumnIds is not null && fk.ColumnPairs.Count == targetColumnIds.Count && !joinsCoverKey
                && fk.ColumnPairs.All(pair => parentTable.FindColumn(pair.ParentColumnId) is not null))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL037", DiagnosticSeverity.Error, $"外键“{fkLabel}”的父列与目标键“{targetConstraintName}”的列集合不一致。",
                    fk.Id, fkLabel, "请在连接中将目标键的每个父列恰好映射一次。"));
            }

            for (int i = 0; i < fk.ColumnPairs.Count; i++)
            {
                ForeignKeyColumnPair pair = fk.ColumnPairs[i];
                Column? parentCol = parentTable.FindColumn(pair.ParentColumnId);
                Column? childCol = childTable.FindColumn(pair.ChildColumnId);

                if (parentCol is null || childCol is null)
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL027",
                        DiagnosticSeverity.Error,
                        $"外键“{fkLabel}”第 {i + 1} 组列配对指向了不存在的列。",
                        fk.Id,
                        fkLabel,
                        "请检查并修复失效的列映射。"));
                    continue;
                }

                // SQL Anywhere 的 DBMS 定义显式允许重新排列复合连接。
                if (joinsCoverKey && document.TargetDialect != DatabaseDialectKind.SqlAnywhere
                    && !string.Equals(targetColumnIds![i], pair.ParentColumnId, StringComparison.Ordinal))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL028",
                        DiagnosticSeverity.Warning,
                        $"外键“{fkLabel}”第 {i + 1} 组父列“{parentCol.Code}”与目标键“{targetConstraintName}”定义顺序不完全一致。",
                        fk.Id,
                        fkLabel,
                        "建议保持外键父列配对顺序与父表复合键列顺序严格一致。"));
                }

                string childLocation = $"{childTable.GetQualifiedCode()}.{childCol.Code}";
                if (childCol.IsIdentity && reportedIdentityColumns.Add(childCol.Id))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL036", DiagnosticSeverity.Warning, $"外键列“{childLocation}”设置了自增属性。",
                        childCol.Id, childLocation, "请在该列的属性中取消自增设置。"));
                }

                if (parentCol.LogicalType != childCol.LogicalType || !HaveMatchingTypeParameters(parentCol, childCol, document.TargetDialect))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL029",
                        DiagnosticSeverity.Error,
                        $"外键“{fkLabel}”的子列“{childLocation}”与父列“{parentTable.GetQualifiedCode()}.{parentCol.Code}”的数据类型或类型参数不一致。",
                        childCol.Id,
                        childLocation,
                        "请统一外键子列与父列的逻辑类型及长度/精度。"));
                }

                if ((fk.DeleteAction == ReferentialAction.SetNull || fk.UpdateAction == ReferentialAction.SetNull) && !childCol.IsNullable)
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL030",
                        DiagnosticSeverity.Error,
                        $"外键“{fkLabel}”配置了 SET NULL 动作，但子列 {childTable.Code}.{childCol.Code} 不允许为空。",
                        fk.Id,
                        fkLabel,
                        "请将子列设为可空或修改引用完整性动作。"));
                }
            }
        }
    }

    /// <summary>按模型的目标方言比较连接列的长度与定点数精度，未填写的参数采用 DDL 使用的隐含值。</summary>
    /// <param name="parent">父表目标键的列。</param>
    /// <param name="child">子表外键的列。</param>
    /// <param name="dialect">当前模型的目标 DBMS。</param>
    /// <returns>两列适用的类型参数一致时返回真。</returns>
    public static bool HaveMatchingTypeParameters(Column parent, Column child, DatabaseDialectKind dialect)
    {
        // 显式物理类型优先于分开的长度/精度字段，后者可能仍留有上次选择类型时的值。
        if (!string.IsNullOrWhiteSpace(parent.DialectTypeOverride) || !string.IsNullOrWhiteSpace(child.DialectTypeOverride))
        {
            // 用户可录入同义名，无法用字符串可靠判断两段物理类型是否等价。
            return true;
        }

        switch (parent.LogicalType)
        {
            case LogicalDataType.Char:
                return (parent.Length ?? 1) == (child.Length ?? 1);
            case LogicalDataType.VarChar:
            case LogicalDataType.NVarChar:
                return (parent.Length ?? 255) == (child.Length ?? 255);
            case LogicalDataType.Binary when dialect is DatabaseDialectKind.SqlServer or DatabaseDialectKind.SqlAnywhere:
                return parent.Length == child.Length;
            case LogicalDataType.Binary when dialect == DatabaseDialectKind.MySql:
                return (parent.Length ?? 255) == (child.Length ?? 255);
            case LogicalDataType.Decimal when dialect == DatabaseDialectKind.SqlAnywhere:
                int parentScale = parent.Scale ?? (parent.Precision is null && !parent.IsIdentity ? 6 : 0);
                int childScale = child.Scale ?? (child.Precision is null && !child.IsIdentity ? 6 : 0);
                return (parent.Precision ?? 30) == (child.Precision ?? 30) && parentScale == childScale;
            case LogicalDataType.Decimal:
                return (parent.Precision ?? 18) == (child.Precision ?? 18) &&
                    (dialect == DatabaseDialectKind.SqlServer ? parent.EffectiveScale == child.EffectiveScale : (parent.Scale ?? 2) == (child.Scale ?? 2));
            default:
                return true;
        }
    }

    /// <summary>
    /// 检测物理外键有向图中是否存在环路（如两张独立表互相引用），并给出延迟外键生成提示。
    /// </summary>
    /// <param name="document">模型文档。</param>
    /// <param name="tableMap">表标识索引字典。</param>
    /// <param name="diagnostics">诊断收集列表。</param>
    private static void DetectForeignKeyCycles(
        ModelDocument document,
        Dictionary<string, Table> tableMap,
        List<ModelDiagnostic> diagnostics)
    {
        Dictionary<string, List<string>> adjacency = new(StringComparer.Ordinal);
        foreach (Table table in document.Tables)
        {
            adjacency[table.Id] = [];
        }

        foreach (ForeignKey fk in document.ForeignKeys)
        {
            if (tableMap.ContainsKey(fk.ChildTableId) && tableMap.ContainsKey(fk.ParentTableId))
            {
                adjacency[fk.ChildTableId].Add(fk.ParentTableId);
            }
        }

        Dictionary<string, int> visitState = new(StringComparer.Ordinal); // 0=未访问, 1=访问中, 2=已完成
        bool hasCycle = false;

        foreach (string tableId in adjacency.Keys)
        {
            if (visitState.GetValueOrDefault(tableId) == 0 && HasCycleDfs(tableId, adjacency, visitState))
            {
                hasCycle = true;
                break;
            }
        }

        if (hasCycle)
        {
            diagnostics.Add(new ModelDiagnostic(
                "MDL031",
                DiagnosticSeverity.Info,
                "检测到外键引用环路（包含循环外键或自引用）。DDL 生成器将先建表再通过独立 ALTER TABLE 语句延迟创建外键约束。",
                null,
                "模型外键拓扑",
                "循环外键属于受支持场景；请留意在部分数据库中级联删除策略限制。"));
        }
    }

    /// <summary>
    /// 使用三色深度优先搜索检查有向图中是否存在环路。
    /// </summary>
    /// <param name="current">当前遍历的表标识。</param>
    /// <param name="adjacency">子表到父表的邻接表。</param>
    /// <param name="visitState">三色状态映射。</param>
    /// <returns>若发现回边（环路）则返回 <c>true</c>。</returns>
    private static bool HasCycleDfs(
        string current,
        Dictionary<string, List<string>> adjacency,
        Dictionary<string, int> visitState)
    {
        visitState[current] = 1;
        foreach (string next in adjacency[current])
        {
            int state = visitState.GetValueOrDefault(next);
            if (state == 1)
            {
                return true;
            }

            if (state == 0 && HasCycleDfs(next, adjacency, visitState))
            {
                return true;
            }
        }

        visitState[current] = 2;
        return false;
    }

    /// <summary>
    /// 校验各图纸上的表符号与外键连线符号是否指向有效的领域对象，报告悬空视图引用。
    /// </summary>
    /// <param name="document">模型文档。</param>
    /// <param name="tableMap">有效表标识字典。</param>
    /// <param name="diagnostics">诊断收集列表。</param>
    private static void ValidateDiagrams(
        ModelDocument document,
        Dictionary<string, Table> tableMap,
        List<ModelDiagnostic> diagnostics)
    {
        HashSet<string> foreignKeyIds = document.ForeignKeys.Select(fk => fk.Id).ToHashSet(StringComparer.Ordinal);

        foreach (Diagram diagram in document.Diagrams)
        {
            HashSet<string> symbolIds = new(StringComparer.Ordinal);

            foreach (TableSymbol symbol in diagram.TableSymbols)
            {
                symbolIds.Add(symbol.Id);
                if (!tableMap.ContainsKey(symbol.TableId))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL040",
                        DiagnosticSeverity.Warning,
                        $"图纸“{diagram.Name}”中的表符号（{symbol.Id}）指向了不存在的表标识（{symbol.TableId}）。",
                        diagram.Id,
                        diagram.Name,
                        "可从图纸中安全移除该悬空符号。"));
                }
            }

            foreach (ForeignKeySymbol fkSymbol in diagram.ForeignKeySymbols)
            {
                if (!foreignKeyIds.Contains(fkSymbol.ForeignKeyId))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL041",
                        DiagnosticSeverity.Warning,
                        $"图纸“{diagram.Name}”中的连线符号指向了不存在的外键（{fkSymbol.ForeignKeyId}）。",
                        diagram.Id,
                        diagram.Name,
                        "可清理该悬空外键连线符号。"));
                }
                else if (!symbolIds.Contains(fkSymbol.SourceTableSymbolId) || !symbolIds.Contains(fkSymbol.TargetTableSymbolId))
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "MDL042",
                        DiagnosticSeverity.Warning,
                        $"图纸“{diagram.Name}”中的外键连线符号（{fkSymbol.Id}）关联的表符号不完整。",
                        diagram.Id,
                        diagram.Name,
                        "请重新布局或刷新该图纸的外键连线。"));
                }
            }
        }
    }

    /// <summary>
    /// 校验概念数据模型（CDM）：检查未被引用的数据项、缺少主标识的概念实体及悬空关系。
    /// </summary>
    /// <param name="document">模型文档。</param>
    /// <param name="diagnostics">诊断收集器。</param>
    private static void ValidateConceptualModel(ModelDocument document, List<ModelDiagnostic> diagnostics)
    {
        HashSet<string> usedDataItemIds = new(StringComparer.Ordinal);
        HashSet<string> entityIds = document.ConceptualEntities.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);

        foreach (Domain.Conceptual.ConceptualEntity entity in document.ConceptualEntities)
        {
            bool hasPrimaryId = false;
            foreach (Domain.Conceptual.ConceptualAttribute attr in entity.Attributes)
            {
                usedDataItemIds.Add(attr.DataItemId);
                if (attr.IsPrimaryIdentifier)
                {
                    hasPrimaryId = true;
                }

                if (document.FindDataItem(attr.DataItemId) is null)
                {
                    diagnostics.Add(new ModelDiagnostic(
                        "CDM001",
                        DiagnosticSeverity.Error,
                        $"概念实体“{entity.DisplayName}”引用了不存在的 DataItem（{attr.DataItemId}）。",
                        entity.Id,
                        $"CDM.{entity.Code}"));
                }
            }

            if (!hasPrimaryId && entity.Attributes.Count > 0)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "CDM002",
                    DiagnosticSeverity.Info,
                    $"概念实体“{entity.DisplayName}”未指定主标识符，正向转 LDM 时建议先标注主标识属性。",
                    entity.Id,
                    $"CDM.{entity.Code}"));
            }
        }

        foreach (Domain.Conceptual.DataItem dataItem in document.DataItems)
        {
            if (!usedDataItemIds.Contains(dataItem.Id))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "CDM003",
                    DiagnosticSeverity.Info,
                    $"概念数据项“{dataItem.DisplayName} ({dataItem.Code})”尚未被任何概念实体引用。",
                    dataItem.Id,
                    $"DataItem.{dataItem.Code}"));
            }
        }

        foreach (Domain.Conceptual.ConceptualRelationship rel in document.ConceptualRelationships)
        {
            if (!entityIds.Contains(rel.EntityOneId) || !entityIds.Contains(rel.EntityTwoId))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "CDM004",
                    DiagnosticSeverity.Error,
                    $"概念关系“{rel.DisplayName}”指向了不存在的概念实体。",
                    rel.Id,
                    $"CDM.{rel.Code}"));
            }
        }
    }

    /// <summary>
    /// 校验业务流程模型（BPM）：检查开始/结束节点完整性、决策网关多分支出口与悬空流转连线。
    /// </summary>
    /// <param name="document">模型文档。</param>
    /// <param name="diagnostics">诊断收集器。</param>
    private static void ValidateBpmModel(ModelDocument document, List<ModelDiagnostic> diagnostics)
    {
        if (document.BpmNodes.Count == 0)
        {
            return;
        }

        bool hasStart = document.BpmNodes.Any(n => n.Kind == Domain.BusinessProcess.BpmNodeKind.StartEvent);
        bool hasEnd = document.BpmNodes.Any(n => n.Kind == Domain.BusinessProcess.BpmNodeKind.EndEvent);

        if (!hasStart)
        {
            diagnostics.Add(new ModelDiagnostic(
                "BPM001",
                DiagnosticSeverity.Warning,
                "业务流程图缺少开始事件节点（StartEvent）。",
                location: "BPM 流程图",
                suggestion: "请添加一个“开始”节点明确流程入口。"));
        }

        if (!hasEnd)
        {
            diagnostics.Add(new ModelDiagnostic(
                "BPM002",
                DiagnosticSeverity.Warning,
                "业务流程图缺少结束事件节点（EndEvent）。",
                location: "BPM 流程图",
                suggestion: "请至少添加一个“结束”节点形成闭环流程。"));
        }

        HashSet<string> nodeIds = document.BpmNodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        var participantIds = document.BpmLanes.Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        foreach (Domain.BusinessProcess.BpmFlow flow in document.BpmFlows)
        {
            bool allowsParticipant = flow.Kind is Domain.BusinessProcess.BpmFlowKind.Message or Domain.BusinessProcess.BpmFlowKind.Conversation;
            bool HasEndpoint(string id) => nodeIds.Contains(id) || allowsParticipant && participantIds.Contains(id);
            if (!HasEndpoint(flow.SourceNodeId) || !HasEndpoint(flow.TargetNodeId))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "BPM003",
                    DiagnosticSeverity.Error,
                    $"流程连线“{flow.Label}”连接的源节点或目标节点不存在。",
                    flow.Id,
                    "BPM 流程连线"));
            }
        }

        foreach (Domain.BusinessProcess.BpmNode decision in document.BpmNodes.Where(n => n.Kind == Domain.BusinessProcess.BpmNodeKind.Decision))
        {
            int outCount = document.BpmFlows.Count(f => f.SourceNodeId == decision.Id && f.Kind == Domain.BusinessProcess.BpmFlowKind.Sequence);
            if (outCount < 2)
            {
                diagnostics.Add(new ModelDiagnostic(
                    "BPM004",
                    DiagnosticSeverity.Warning,
                    $"决策网关“{decision.Name}”当前仅有 {outCount} 条出口分支（标准决策节点应至少具备 2 条条件分支）。",
                    decision.Id,
                    $"BPM.{decision.Name}"));
            }
        }
    }

    /// <summary>
    /// 校验面向对象模型（OOM / UML）：检查循环继承以及悬空 UML 关系。
    /// </summary>
    /// <param name="document">模型文档。</param>
    /// <param name="diagnostics">诊断收集器。</param>
    private static void ValidateOomModel(ModelDocument document, List<ModelDiagnostic> diagnostics)
    {
        if (document.OomClassifiers.Count == 0)
        {
            return;
        }

        HashSet<string> classifierIds = document.OomClassifiers.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        Dictionary<string, List<string>> inheritanceGraph = document.OomClassifiers.ToDictionary(c => c.Id, _ => new List<string>(), StringComparer.Ordinal);

        foreach (Domain.ObjectOriented.OomRelationship rel in document.OomRelationships)
        {
            if (!classifierIds.Contains(rel.SourceClassifierId) || !classifierIds.Contains(rel.TargetClassifierId))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "OOM001",
                    DiagnosticSeverity.Error,
                    $"UML 关系“{rel.Name}”指向了不存在的分类器。",
                    rel.Id,
                    "OOM 类图"));
                continue;
            }

            if (rel.Kind == Domain.ObjectOriented.OomRelationKind.Inheritance)
            {
                inheritanceGraph[rel.SourceClassifierId].Add(rel.TargetClassifierId);
            }
        }

        Dictionary<string, int> state = new(StringComparer.Ordinal);
        foreach (string cid in inheritanceGraph.Keys)
        {
            if (state.GetValueOrDefault(cid) == 0 && HasCycleDfs(cid, inheritanceGraph, state))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "OOM002",
                    DiagnosticSeverity.Error,
                    "检测到 UML 类继承环路（循环继承在 C#/Java/TypeScript 中均非法）。",
                    cid,
                    "OOM 继承关系",
                    "请检查并断开循环继承链。"));
                break;
            }
        }
    }

    /// <summary>
    /// 校验 PDM 视图、触发器及存储过程的基础完整性规则。
    /// </summary>
    /// <param name="document">模型文档。</param>
    /// <param name="tableMap">物理表索引。</param>
    /// <param name="diagnostics">诊断收集器。</param>
    private static void ValidatePdmProgrammability(
        ModelDocument document,
        Dictionary<string, Table> tableMap,
        List<ModelDiagnostic> diagnostics)
    {
        foreach (DatabaseView view in document.Views)
        {
            if (string.IsNullOrWhiteSpace(view.Code) || string.IsNullOrWhiteSpace(view.SqlQuery))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL050",
                    DiagnosticSeverity.Warning,
                    $"数据库视图“{view.DisplayName}”缺少编码或 SELECT 查询正文。",
                    view.Id,
                    view.GetQualifiedCode()));
            }
        }

        foreach (DatabaseTrigger trigger in document.Triggers)
        {
            if (!tableMap.ContainsKey(trigger.TableId))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL051",
                    DiagnosticSeverity.Error,
                    $"触发器“{trigger.Name}”附着的目标表（{trigger.TableId}）不存在。",
                    trigger.Id,
                    trigger.Name));
            }

            if (string.IsNullOrWhiteSpace(trigger.BodySql))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL053",
                    DiagnosticSeverity.Error,
                    $"触发器“{trigger.Name}”缺少 SQL 执行正文。",
                    trigger.Id,
                    trigger.Name,
                    "请为触发器补充完整的执行逻辑正文。"));
            }
        }

        // 校验序列与同义词命名唯一性及目标对象完整性
        HashSet<string> seenSeqSyn = new(StringComparer.OrdinalIgnoreCase);
        foreach (DatabaseSequence seq in document.Sequences)
        {
            string qualified = string.IsNullOrWhiteSpace(seq.Schema) ? seq.Name : $"{seq.Schema}.{seq.Name}";
            if (!string.IsNullOrWhiteSpace(seq.Name) && !seenSeqSyn.Add("SEQ:" + qualified))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL054",
                    DiagnosticSeverity.Error,
                    $"数据库序列“{qualified}”存在重复命名。",
                    seq.Id,
                    qualified,
                    "请修改重复的序列名称。"));
            }
        }

        foreach (DatabaseSynonym syn in document.Synonyms)
        {
            string qualified = string.IsNullOrWhiteSpace(syn.Schema) ? syn.Name : $"{syn.Schema}.{syn.Name}";
            if (!string.IsNullOrWhiteSpace(syn.Name) && !seenSeqSyn.Add("SYN:" + qualified))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL054",
                    DiagnosticSeverity.Error,
                    $"数据库同义词“{qualified}”存在重复命名。",
                    syn.Id,
                    qualified,
                    "请修改重复的同义词名称。"));
            }

            if (string.IsNullOrWhiteSpace(syn.TargetObjectName))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL055",
                    DiagnosticSeverity.Error,
                    $"数据库同义词“{qualified}”未指定目标对象名称。",
                    syn.Id,
                    qualified,
                    "请设置同义词指向的表、视图或序列名称。"));
            }
        }

        // 校验多维星型/雪花模型立方体事实表与维度表引用
        foreach (MultidimensionalCube cube in document.Cubes)
        {
            if (string.IsNullOrWhiteSpace(cube.FactTableId) || !tableMap.ContainsKey(cube.FactTableId))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL056",
                    DiagnosticSeverity.Error,
                    $"多维立方体“{cube.Name}”未绑定有效的中心事实表。",
                    cube.Id,
                    cube.Code,
                    "请为多维立方体指定模型中已存在的事实表。"));
            }
            else if (cube.DimensionTableIds.Count == 0 || cube.DimensionTableIds.Any(dimId => !tableMap.ContainsKey(dimId)))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL056",
                    DiagnosticSeverity.Error,
                    $"多维立方体“{cube.Name}”缺少有效维度表或引用了不存在的维度表。",
                    cube.Id,
                    cube.Code,
                    "请为多维立方体关联至少一张有效维度表。"));
            }
        }

        foreach (StoredProcedure procedure in document.StoredProcedures)
        {
            if (string.IsNullOrWhiteSpace(procedure.BodySql))
            {
                diagnostics.Add(new ModelDiagnostic(
                    "MDL052", DiagnosticSeverity.Warning, $"存储过程“{procedure.Name}”缺少过程正文。",
                    procedure.Id, string.IsNullOrWhiteSpace(procedure.Schema) ? procedure.Name : $"{procedure.Schema}.{procedure.Name}",
                    "请在存储过程的正文中填写 SQL 语句。"));
            }
        }
    }

    /// <summary>
    /// 匹配常规 ASCII 数据库标识符的编译期正则表达式。
    /// </summary>
    /// <returns>正则表达式实例。</returns>
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex IdentifierPattern();
}
