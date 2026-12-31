using Modeling.Domain.Shared;

namespace Modeling.Domain.Conceptual;

/// <summary>
/// 表示概念数据模型（CDM）中的独立可复用数据项（DataItem），一个数据项可被多个概念实体共享引用。
/// </summary>
public sealed class DataItem
{
    /// <summary>
    /// 初始化概念数据项实例。
    /// </summary>
    public DataItem()
    {
    }

    /// <summary>
    /// 获取或设置数据项的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置数据项的业务显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置数据项编码（正向转换为 LDM/PDM 时的默认列名）。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置数据项的标准逻辑数据类型。
    /// </summary>
    public LogicalDataType LogicalType { get; set; } = LogicalDataType.NVarChar;

    /// <summary>源文件通用数据类型代码，供往返保留 numeric、decimal、money 等映射到同一逻辑类型的区别。</summary>
    public string? RawDataType { get; set; }

    /// <summary>
    /// 获取或设置可选长度约束。
    /// </summary>
    public int? Length { get; set; }

    /// <summary>
    /// 获取或设置可选数值精度。
    /// </summary>
    public int? Precision { get; set; }

    /// <summary>
    /// 获取或设置可选小数位数。
    /// </summary>
    public int? Scale { get; set; }

    /// <summary>概念数据项的共享默认值，按原生表达式保存。空白表示未设置，数字零以文本“0”保留。</summary>
    public string? DefaultValue
    {
        get;
        set => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>
    /// 获取或设置数据项的业务定义说明。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置来源 PDM/CDM XML 的原始 ObjectID。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 创建当前概念数据项的深拷贝副本。
    /// </summary>
    /// <returns>独立数据项副本。</returns>
    public DataItem Clone()
    {
        return new DataItem
        {
            Id = Id,
            DisplayName = DisplayName,
            Code = Code,
            LogicalType = LogicalType,
            RawDataType = RawDataType,
            Length = Length,
            Precision = Precision,
            Scale = Scale,
            DefaultValue = DefaultValue,
            Comment = Comment,
            SourceObjectId = SourceObjectId
        };
    }
}
