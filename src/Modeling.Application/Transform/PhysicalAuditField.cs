using Modeling.Domain.Shared;

namespace Modeling.Application.Transform;

/// <summary>生成 PDM 时将追加到物理表的公共字段模板。</summary>
/// <param name="Name">字段显示名称。</param>
/// <param name="Code">数据库字段代码。</param>
/// <param name="Type">使用目标数据库方言映射的逻辑类型。</param>
/// <param name="IsNullable">新增字段是否允许空值。</param>
/// <param name="Comment">可选业务注释，留空时生成 SQL 使用字段显示名称。</param>
/// <param name="Length">用户维护的可变字符串列长度，未设置时为 64。</param>
public sealed record PhysicalAuditField(string Name, string Code, LogicalDataType Type, bool IsNullable = true,
    string Comment = "", int? Length = null, string? RawDataType = null, int? Precision = null, int? Scale = null);
