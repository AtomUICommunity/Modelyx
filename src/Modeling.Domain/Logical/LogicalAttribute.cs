using Modeling.Domain.Shared;

namespace Modeling.Domain.Logical;

/// <summary>
/// 表示逻辑数据模型中实体所包含的业务属性，用于概念/逻辑建模并支持正向转换为物理列。
/// </summary>
public sealed class LogicalAttribute
{
    /// <summary>
    /// 初始化逻辑属性实例。
    /// </summary>
    public LogicalAttribute()
    {
    }

    /// <summary>
    /// 获取或设置逻辑属性的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>来自 CDM 的实体属性绑定标识，用于同步后保留逻辑和物理列的稳定标识。</summary>
    public string? SourceObjectId { get; set; }

    /// <summary>共享定义的稳定身份。属性本身保持独立标识和必填状态。</summary>
    public string? SharedDefinitionId { get; set; }

    /// <summary>
    /// 获取或设置逻辑属性的业务显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置逻辑属性的规范编码（转换到物理列时作为默认列标识符）。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置逻辑属性的抽象数据类型。
    /// </summary>
    public LogicalDataType LogicalType { get; set; } = LogicalDataType.NVarChar;

    /// <summary>导入的 通用类型代码，用于保留源文件数据类型细分及拼写。</summary>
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

    /// <summary>逻辑属性的默认值，按原生表达式保存。空白表示未设置，数字零以文本“0”保留。</summary>
    public string? DefaultValue
    {
        get;
        set => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>
    /// 获取或设置该属性是否为必填项（<c>true</c> 对应物理列 NOT NULL）。
    /// </summary>
    public bool IsMandatory { get; set; }

    /// <summary>
    /// 获取或设置属性的业务注释说明。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前逻辑属性的深拷贝副本。
    /// </summary>
    /// <returns>与当前属性一致的独立副本。</returns>
    public LogicalAttribute Clone()
    {
        return new LogicalAttribute
        {
            Id = Id,
            SourceObjectId = SourceObjectId,
            SharedDefinitionId = SharedDefinitionId,
            DisplayName = DisplayName,
            Code = Code,
            LogicalType = LogicalType,
            RawDataType = RawDataType,
            Length = Length,
            Precision = Precision,
            Scale = Scale,
            DefaultValue = DefaultValue,
            IsMandatory = IsMandatory,
            Comment = Comment
        };
    }
}
