using Modeling.Domain.Shared;

namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据表中的单个列定义，支持显示名与数据库标识符独立修改以及跨方言逻辑类型表达。
/// </summary>
public sealed class Column
{
    /// <summary>
    /// 初始化物理表列定义。
    /// </summary>
    public Column()
    {
    }

    /// <summary>
    /// 获取或设置列的全局稳定标识，重命名列时该标识保持不变以确保键、外键与索引引用不失效。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置面向业务人员的列显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置生成 DDL 时使用的数据库列标识符（Code）。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置列的逻辑数据类型，供不同数据库方言适配器映射物理类型。
    /// </summary>
    public LogicalDataType LogicalType { get; set; } = LogicalDataType.NVarChar;

    /// <summary>
    /// 获取或设置可选的方言特定原始类型覆写文本（为空时按 <see cref="LogicalType"/> 自动映射）。
    /// </summary>
    public string? DialectTypeOverride { get; set; }

    /// <summary>保存各 DBMS 独有的列类型拼写，切换后的脚本只使用当前 DBMS 的覆盖值。</summary>
    public Dictionary<DatabaseDialectKind, string> DialectTypeOverrides { get; set; } = [];

    /// <summary>
    /// 获取或设置可选的数据域稳定标识，用于关联模型中的 <see cref="DataDomain"/>。
    /// </summary>
    public string? DomainId { get; set; }

    /// <summary>
    /// 获取或设置字符串或二进制类型的长度参数（单位为字符或字节，不适用时为 <c>null</c>）。
    /// </summary>
    public int? Length { get; set; }

    /// <summary>
    /// 获取或设置定点小数的总位数精度（范围通常为 1~38，不适用时为 <c>null</c>）。
    /// </summary>
    public int? Precision { get; set; }

    /// <summary>
    /// 获取或设置定点小数的小数位数（须介于 0 与 <see cref="Precision"/> 之间，不适用时为 <c>null</c>）。
    /// </summary>
    public int? Scale { get; set; }

    /// <summary>从概念模型保留 Number 的 SQL Server 类型拼写，尺寸仍由精度与小数位决定。</summary>
    public bool PreferNumeric { get; set; }

    /// <summary>来自源模型的类型族，保留 MAX 及共享同一逻辑类型的原生子类型。</summary>
    public string? ConceptualType { get; set; }

    /// <summary>只指定精度的定点数为整数，完全未指定尺寸时沿用默认的 (18,2)。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int EffectiveScale => Scale ?? (Precision.HasValue ? 0 : 2);

    /// <summary>
    /// 获取或设置该列是否允许为空值（<c>true</c> 表示 NULL，<c>false</c> 表示 NOT NULL）。
    /// </summary>
    public bool IsNullable { get; set; } = true;

    /// <summary>
    /// 获取或设置该列是否为数据库自增标识列（如 SQL Server IDENTITY、PostgreSQL IDENTITY）。
    /// </summary>
    public bool IsIdentity { get; set; }

    /// <summary>
    /// 获取或设置可选的列默认值 SQL 表达式文本。
    /// </summary>
    public string? DefaultValue { get; set; }

    /// <summary>
    /// 获取或设置可选的计算列 SQL 表达式（非空时生成 <c>AS (...)</c> 或 <c>GENERATED ALWAYS AS (...)</c>）。
    /// </summary>
    public string? ComputedExpression { get; set; }

    /// <summary>
    /// 获取或设置可选的列级检查约束 SQL 表达式（如 <c>&gt;= 0</c>）。
    /// </summary>
    public string? CheckExpression { get; set; }

    /// <summary>
    /// 获取或设置自增标识列的起始种子值（默认 1）。
    /// </summary>
    public int IdentitySeed { get; set; } = 1;

    /// <summary>
    /// 获取或设置自增标识列的递增步长（默认 1）。
    /// </summary>
    public int IdentityIncrement { get; set; } = 1;

    /// <summary>
    /// 获取或设置列的业务说明注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置当列由逻辑模型转换或 PDM 导入生成时的原始对象标识，用于血缘追溯与诊断定位。
    /// </summary>
    public string? SourceObjectId { get; set; }

    /// <summary>
    /// 创建当前列定义的深拷贝副本。
    /// </summary>
    /// <returns>包含相同属性值的独立列副本。</returns>
    public Column Clone()
    {
        return new Column
        {
            Id = Id,
            DisplayName = DisplayName,
            Code = Code,
            LogicalType = LogicalType,
            DialectTypeOverride = DialectTypeOverride,
            DialectTypeOverrides = new(DialectTypeOverrides),
            DomainId = DomainId,
            Length = Length,
            Precision = Precision,
            Scale = Scale,
            PreferNumeric = PreferNumeric,
            ConceptualType = ConceptualType,
            IsNullable = IsNullable,
            IsIdentity = IsIdentity,
            DefaultValue = DefaultValue,
            ComputedExpression = ComputedExpression,
            CheckExpression = CheckExpression,
            IdentitySeed = IdentitySeed,
            IdentityIncrement = IdentityIncrement,
            Comment = Comment,
            SourceObjectId = SourceObjectId
        };
    }
}
