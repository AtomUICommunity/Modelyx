using Modeling.Domain.Shared;

namespace Modeling.Domain.Configuration;

/// <summary>
/// 表示自定义 DBMS 方言配置（对应 <c>.xdb</c> 资源文件）中的单条逻辑到物理数据类型映射规则。
/// </summary>
public sealed class DbmsTypeMappingRule
{
    /// <summary>初始化方言类型映射规则。</summary>
    public DbmsTypeMappingRule()
    {
    }

    /// <summary>获取或设置标准逻辑数据类型。</summary>
    public LogicalDataType LogicalType { get; set; } = LogicalDataType.NVarChar;

    /// <summary>获取或设置目标方言物理类型模板（支持 <c>{len}</c>、<c>{p}</c>、<c>{s}</c> 占位符）。</summary>
    public string PhysicalTypeTemplate { get; set; } = "NVARCHAR({len})";

    /// <summary>
    /// 创建当前映射规则的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public DbmsTypeMappingRule Clone()
    {
        return new DbmsTypeMappingRule
        {
            LogicalType = LogicalType,
            PhysicalTypeTemplate = PhysicalTypeTemplate
        };
    }
}
