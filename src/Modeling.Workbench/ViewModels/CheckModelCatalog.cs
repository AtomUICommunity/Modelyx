using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;

namespace Modeling.Workbench.ViewModels;

/// <summary>提供用户可以选择的校验规则，以及当前模型中可作为诊断目标的对象。</summary>
internal static class CheckModelCatalog
{
    /// <summary>列出内置校验器支持的规则。规则是否已触发不影响参数列表。</summary>
    public static IEnumerable<CheckRuleViewModel> Rules()
    {
        yield return new("MDL001", "表 · 缺少代码");
        yield return new("MDL002", "表 · 代码含非常规字符", DiagnosticSeverity.Warning);
        yield return new("MDL003", "表 · 限定名称重复");
        yield return new("MDL004", "表 · 没有列", DiagnosticSeverity.Warning);
        yield return new("MDL010", "表 · 缺少主键", DiagnosticSeverity.Info);
        yield return new("MDL011", "表 · 存在多个主键");
        yield return new("MDL034", "表 · 存在多个自增列");
        yield return new("MDL005", "列 · 缺少代码");
        yield return new("MDL006", "列 · 代码重复");
        yield return new("MDL007", "列 · 长度无效");
        yield return new("MDL008", "列 · 精度无效");
        yield return new("MDL009", "列 · 小数位数无效");
        yield return new("MDL014", "列 · 可空主键列");
        yield return new("MDL019", "列 · 自增类型无效");
        yield return new("MDL036", "列 · 自增列用作外键", DiagnosticSeverity.Warning);
        yield return new("MDL012", "键 · 没有列");
        yield return new("MDL013", "键 · 引用的列不存在");
        yield return new("MDL032", "键 · 名称重复");
        yield return new("MDL033", "键 · 包含其他候选键", DiagnosticSeverity.Warning);
        yield return new("MDL015", "索引 · 缺少名称");
        yield return new("MDL016", "索引 · 名称重复");
        yield return new("MDL017", "索引 · 没有列");
        yield return new("MDL018", "索引 · 引用的列不存在");
        yield return new("MDL035", "索引 · 定义重复", DiagnosticSeverity.Warning);
        yield return new("MDL020", "引用 · 缺少约束名称");
        yield return new("MDL021", "引用 · 约束名称重复");
        yield return new("MDL022", "引用 · 父表不存在");
        yield return new("MDL023", "引用 · 子表不存在");
        yield return new("MDL024", "引用 · 目标键无效");
        yield return new("MDL025", "引用 · 缺少列映射");
        yield return new("MDL026", "引用 · 目标键列数不符");
        yield return new("MDL027", "引用 · 映射的列不存在");
        yield return new("MDL028", "引用 · 映射顺序不符", DiagnosticSeverity.Warning);
        yield return new("MDL029", "引用 · 列类型不匹配");
        yield return new("MDL030", "引用 · SET NULL 与非空列冲突");
        yield return new("MDL031", "引用 · 循环依赖", DiagnosticSeverity.Info);
        yield return new("MDL037", "引用 · 映射未覆盖目标键");
        yield return new("MDL040", "图 · 表符号的目标不存在", DiagnosticSeverity.Warning);
        yield return new("MDL041", "图 · 引用符号的目标不存在", DiagnosticSeverity.Warning);
        yield return new("MDL042", "图 · 引用符号端点不完整", DiagnosticSeverity.Warning);
        yield return new("MDL050", "视图 · 缺少编码或查询", DiagnosticSeverity.Warning);
        yield return new("MDL051", "触发器 · 目标表不存在");
        yield return new("MDL052", "存储过程 · 正文为空", DiagnosticSeverity.Warning);
        yield return new("MDL053", "触发器 · 缺少 SQL 执行正文");
        yield return new("MDL054", "序列/同义词 · 命名重复");
        yield return new("MDL055", "同义词 · 缺少目标对象");
        yield return new("MDL056", "多维立方体 · 事实表或维度表无效");
        yield return new("CDM001", "实体 · 数据项不存在");
        yield return new("CDM002", "实体 · 缺少主标识符", DiagnosticSeverity.Info);
        yield return new("CDM003", "数据项 · 尚未被引用", DiagnosticSeverity.Info);
        yield return new("CDM004", "概念关系 · 端点不存在");
        yield return new("BPM001", "业务流程 · 缺少开始事件", DiagnosticSeverity.Warning);
        yield return new("BPM002", "业务流程 · 缺少结束事件", DiagnosticSeverity.Warning);
        yield return new("BPM003", "业务流程 · 流转端点不存在");
        yield return new("BPM004", "业务流程 · 决策网关分支不足", DiagnosticSeverity.Warning);
        yield return new("OOM001", "类关系 · 端点不存在");
        yield return new("OOM002", "类关系 · 循环继承");
    }

    /// <summary>从当前文档构建选择列表，保留无图形表示的对象及全局规则的入口。</summary>
    public static IEnumerable<CheckObjectViewModel> Objects(ModelDocument doc)
    {
        yield return new(doc.Id, $"模型 · {doc.DisplayName}（全局检查）");
        foreach (var table in doc.Tables)
        {
            string name = table.GetQualifiedCode();
            yield return new(table.Id, $"表 · {name}");
            foreach (var column in table.Columns) yield return new(column.Id, $"列 · {name}.{column.Code}", table.Id);
            foreach (var key in table.Keys) yield return new(key.Id, $"键 · {name}.{key.Name}", table.Id);
            foreach (var index in table.Indexes) yield return new(index.Id, $"索引 · {name}.{index.Name}", table.Id);
        }

        foreach (var item in doc.ForeignKeys) yield return new(item.Id, $"引用 · {item.ConstraintName}");
        foreach (var item in doc.Diagrams) yield return new(item.Id, $"图 · {item.Name}");
        foreach (var item in doc.Views) yield return new(item.Id, $"视图 · {item.DisplayName}");
        foreach (var item in doc.Triggers) yield return new(item.Id, $"触发器 · {item.Name}");
        foreach (var item in doc.StoredProcedures) yield return new(item.Id, $"存储过程 · {item.Name}");
        foreach (var item in doc.Sequences) yield return new(item.Id, $"序列 · {item.Name}");
        foreach (var item in doc.Synonyms) yield return new(item.Id, $"同义词 · {item.Name}");
        foreach (var item in doc.Cubes) yield return new(item.Id, $"多维立方体 · {item.Name}");
        foreach (var item in doc.ConceptualEntities) yield return new(item.Id, $"实体 · {item.DisplayName}");
        foreach (var item in doc.DataItems) yield return new(item.Id, $"数据项 · {item.DisplayName}");
        foreach (var item in doc.ConceptualRelationships) yield return new(item.Id, $"概念关系 · {item.DisplayName}");
        foreach (var item in doc.BpmNodes) yield return new(item.Id, $"业务流程节点 · {item.Name}");
        foreach (var item in doc.BpmFlows) yield return new(item.Id, $"业务流程连线 · {item.Label}");
        foreach (var item in doc.OomClassifiers) yield return new(item.Id, $"分类器 · {item.Name}");
        foreach (var item in doc.OomRelationships) yield return new(item.Id, $"类关系 · {item.Name}");
    }
}
