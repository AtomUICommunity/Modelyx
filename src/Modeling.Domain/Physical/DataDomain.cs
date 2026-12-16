using Modeling.Domain.Shared;

namespace Modeling.Domain.Physical;

/// <summary>
/// 表示可复用的物理数据域（对应 中的 PhysicalDomain），用于统一管理列类型与长度精度标准。
/// </summary>
public sealed class DataDomain
{
    /// <summary>
    /// 初始化数据域实例。
    /// </summary>
    public DataDomain()
    {
    }

    /// <summary>
    /// 获取或设置数据域的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置数据域的业务显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置数据域的编码标识符。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置数据域对应的标准逻辑数据类型。
    /// </summary>
    public LogicalDataType LogicalType { get; set; } = LogicalDataType.NVarChar;

    /// <summary>
    /// 获取或设置可选的字符串或二进制长度（正整数，不适用时为 <c>null</c>）。
    /// </summary>
    public int? Length { get; set; }

    /// <summary>
    /// 获取或设置可选的十进制总精度位数（仅对数值类型有意义）。
    /// </summary>
    public int? Precision { get; set; }

    /// <summary>
    /// 获取或设置可选的十进制小数位数（须不大于精度）。
    /// </summary>
    public int? Scale { get; set; }

    /// <summary>
    /// 获取或设置导入来源的原始数据类型文本，用于记录未完全映射的方言细节。
    /// </summary>
    public string? RawDataType { get; set; }

    /// <summary>原始类型文本所在数据库；切换数据库时以逻辑类型重新映射。</summary>
    public DatabaseDialectKind? RawTypeDialect { get; set; }

    /// <summary>原生声明对应的逻辑类型和参数，用于识别用户编辑后已过期的厂商拼写。</summary>
    public string? RawTypeSignature { get; set; }

    /// <summary>返回不随区域设置变化的逻辑类型签名。</summary>
    public string GetTypeSignature() => FormattableString.Invariant($"{LogicalType}|{Length}|{Precision}|{Scale}");

    /// <summary>
    /// 获取或设置数据域的说明注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>定义该物理数据域的包标识，根层定义为空。</summary>
    public string? PackageId { get; set; }

    /// <summary>
    /// 创建当前数据域的深拷贝副本。
    /// </summary>
    /// <returns>与当前数据域属性一致的独立副本。</returns>
    public DataDomain Clone()
    {
        return new DataDomain
        {
            Id = Id,
            PackageId = PackageId,
            DisplayName = DisplayName,
            Code = Code,
            LogicalType = LogicalType,
            Length = Length,
            Precision = Precision,
            Scale = Scale,
            RawDataType = RawDataType,
            RawTypeDialect = RawTypeDialect,
            RawTypeSignature = RawTypeSignature,
            Comment = Comment
        };
    }
}
