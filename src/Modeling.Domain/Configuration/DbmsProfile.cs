using Modeling.Domain.Shared;

namespace Modeling.Domain.Configuration;

/// <summary>
/// 表示用户可编辑的 DBMS 方言资源配置（对应 <c>.xdb</c> 配置文件），支持自定义命名规范、定界符与类型模板。
/// </summary>
public sealed class DbmsProfile
{
    /// <summary>初始化 DBMS 配置实例。</summary>
    public DbmsProfile()
    {
    }

    /// <summary>获取或设置配置唯一标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>获取或设置配置显示名称（如“企业 SQL Server 2022 规范”）。</summary>
    public string Name { get; set; } = "默认 SQL Server 2022 规范";

    /// <summary>获取或设置适用的数据库方言类型。</summary>
    public DatabaseDialectKind Dialect { get; set; } = DatabaseDialectKind.SqlServer;

    /// <summary>获取或设置外键命名模板（如 <c>FK_{Child}_{Parent}</c>）。</summary>
    public string ForeignKeyNameTemplate { get; set; } = "FK_{Child}_{Parent}";

    /// <summary>获取或设置主键命名模板（如 <c>PK_{Table}</c>）。</summary>
    public string PrimaryKeyNameTemplate { get; set; } = "PK_{Table}";

    /// <summary>获取或设置自定义逻辑到物理类型映射覆盖列表。</summary>
    public List<DbmsTypeMappingRule> TypeMappings { get; set; } = [];

    /// <summary>
    /// 创建当前 DBMS 配置的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public DbmsProfile Clone()
    {
        return new DbmsProfile
        {
            Id = Id,
            Name = Name,
            Dialect = Dialect,
            ForeignKeyNameTemplate = ForeignKeyNameTemplate,
            PrimaryKeyNameTemplate = PrimaryKeyNameTemplate,
            TypeMappings = TypeMappings.Select(m => m.Clone()).ToList()
        };
    }
}
