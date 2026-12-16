namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据模型（PDM）中的数据库视图定义（View），支持独立 DDL 生成与图纸展示。
/// </summary>
public sealed class DatabaseView
{
    /// <summary>
    /// 初始化物理视图实例。
    /// </summary>
    public DatabaseView()
    {
    }

    /// <summary>
    /// 获取或设置视图的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>原生视图定义所属的物理包，根级视图为空。</summary>
    public string? PackageId { get; set; }

    /// <summary>
    /// 获取或设置视图所属数据库架构名。
    /// </summary>
    public string Schema { get; set; } = "dbo";

    /// <summary>
    /// 获取或设置视图的业务显示名称。
    /// </summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置视图的物理 SQL 标识符（Code）。
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置视图的 SELECT 查询语句正文。
    /// </summary>
    public string SqlQuery { get; set; } = "SELECT 1 AS Id";

    /// <summary>
    /// 获取或设置视图的业务注释说明。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 获取带架构前缀的限定视图名称。
    /// </summary>
    /// <returns>限定视图标识符。</returns>
    public string GetQualifiedCode()
    {
        return string.IsNullOrWhiteSpace(Schema) ? Code : $"{Schema}.{Code}";
    }

    /// <summary>
    /// 创建当前数据库视图对象的深拷贝副本。
    /// </summary>
    /// <returns>独立视图副本。</returns>
    public DatabaseView Clone()
    {
        return new DatabaseView
        {
            Id = Id,
            PackageId = PackageId,
            Schema = Schema,
            DisplayName = DisplayName,
            Code = Code,
            SqlQuery = SqlQuery,
            Comment = Comment
        };
    }
}
