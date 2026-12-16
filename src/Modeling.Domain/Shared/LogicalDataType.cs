namespace Modeling.Domain.Shared;

/// <summary>
/// 表示与具体数据库方言解耦的逻辑数据类型，供物理类型映射和跨方言生成使用。
/// </summary>
public enum LogicalDataType
{
    /// <summary>
    /// 32 位有符号整数类型。
    /// </summary>
    Integer = 0,

    /// <summary>
    /// 64 位有符号长整数类型。
    /// </summary>
    BigInteger = 1,

    /// <summary>
    /// 16 位有符号短整数类型。
    /// </summary>
    SmallInteger = 2,

    /// <summary>
    /// 定点十进制小数类型，需要配合精度（Precision）和小数位（Scale）使用。
    /// </summary>
    Decimal = 3,

    /// <summary>
    /// 双精度浮点类型。
    /// </summary>
    Double = 4,

    /// <summary>
    /// 布尔逻辑类型。
    /// </summary>
    Boolean = 5,

    /// <summary>
    /// 可变长度单字节/ASCII 字符串类型，通常需要长度（Length）。
    /// </summary>
    VarChar = 6,

    /// <summary>
    /// 可变长度 Unicode 字符串类型，通常需要长度（Length）。
    /// </summary>
    NVarChar = 7,

    /// <summary>
    /// 定长字符串类型，需要正整数长度（Length）。
    /// </summary>
    Char = 8,

    /// <summary>
    /// 长文本大字段类型。
    /// </summary>
    Text = 9,

    /// <summary>
    /// 仅包含日期部分的类型。
    /// </summary>
    Date = 10,

    /// <summary>
    /// 包含日期与时间的类型。
    /// </summary>
    DateTime = 11,

    /// <summary>
    /// 带精度或时区语义的时间戳类型。
    /// </summary>
    Timestamp = 12,

    /// <summary>
    /// 全局唯一标识符（UUID / UNIQUEIDENTIFIER）。
    /// </summary>
    Guid = 13,

    /// <summary>
    /// 二进制字节序列类型。
    /// </summary>
    Binary = 14,

    /// <summary>
    /// JSON 结构化文本类型。
    /// </summary>
    Json = 15
}
