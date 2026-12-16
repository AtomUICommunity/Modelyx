namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据模型中的数据库存储过程定义（StoredProcedure）。
/// </summary>
public sealed class StoredProcedure
{
    /// <summary>
    /// 初始化存储过程实例。
    /// </summary>
    public StoredProcedure()
    {
    }

    /// <summary>
    /// 获取或设置存储过程的全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>原生过程定义所属的物理包，根级过程为空。</summary>
    public string? PackageId { get; set; }

    /// <summary>的完整 Definition，可含 DBMS 宏、过程头及主体。</summary>
    public string? NativeDefinition { get; set; }

    /// <summary>源文件过程的显示名；新建过程默认使用物理名称。</summary>
    public string? NativeDisplayName { get; set; }

    /// <summary>
    /// 获取或设置所属数据库架构名。
    /// </summary>
    public string Schema { get; set; } = "dbo";

    /// <summary>
    /// 获取或设置存储过程物理名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置参数签名文本（例如 <c>@OrderId BIGINT</c>）。
    /// </summary>
    public string ParametersSignature { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置过程主体 SQL 脚本。
    /// </summary>
    public string BodySql { get; set; } = "SELECT 1;";

    /// <summary>
    /// 获取或设置业务说明注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前存储过程对象的深拷贝副本。
    /// </summary>
    /// <returns>独立存储过程副本。</returns>
    public StoredProcedure Clone()
    {
        return new StoredProcedure
        {
            Id = Id,
            PackageId = PackageId,
            NativeDefinition = NativeDefinition,
            NativeDisplayName = NativeDisplayName,
            Schema = Schema,
            Name = Name,
            ParametersSignature = ParametersSignature,
            BodySql = BodySql,
            Comment = Comment
        };
    }
}
