using Modeling.Domain.Shared;

namespace Modeling.Workbench.Services.AuditFields;

/// <summary>个人字段库中的一条定义。代码或名称可以修改，稳定标识供生成向导保留勾选。</summary>
/// <param name="Id">该定义在字段库中的唯一标识。</param>
/// <param name="Name">物理字段显示名称。</param>
/// <param name="Code">物理列代码，不区分大小写。</param>
/// <param name="Type">由目标数据库映射的逻辑类型。</param>
/// <param name="IsNullable">生成的列是否允许为空。</param>
/// <param name="Length">字符串长度，留空使用默认长度 64。</param>
public sealed record AuditFieldDefinition(string Id, string Name, string Code, LogicalDataType Type, bool IsNullable, int? Length = null, string? RawDataType = null, int? Precision = null, int? Scale = null);
