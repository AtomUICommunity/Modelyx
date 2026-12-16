namespace Modeling.Domain.Physical;

/// <summary>
/// 表示物理数据模型中的数据库角色/用户对象权限授予定义（PDM Role / User Grant）。
/// </summary>
public sealed class DatabaseGrant
{
    /// <summary>
    /// 初始化数据库权限授予实例。
    /// </summary>
    public DatabaseGrant()
    {
    }

    /// <summary>
    /// 获取或设置权限定义全局稳定标识。
    /// </summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// 获取或设置被授权主体名称（数据库角色或用户名，例如 <c>app_readonly</c>）。
    /// </summary>
    public string PrincipalName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置主体类型（<c>Role</c> 或 <c>User</c>）。
    /// </summary>
    public string PrincipalKind { get; set; } = "Role";

    /// <summary>
    /// 获取或设置授予的权限列表（例如 <c>SELECT</c>、<c>SELECT, INSERT, UPDATE</c> 或 <c>ALL</c>）。
    /// </summary>
    public string Privileges { get; set; } = "SELECT";

    /// <summary>
    /// 获取或设置受权目标对象限定名（例如 <c>dbo.Orders</c>）。
    /// </summary>
    public string TargetObjectName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置权限说明注释。
    /// </summary>
    public string Comment { get; set; } = string.Empty;

    /// <summary>
    /// 创建当前权限定义的深拷贝副本。
    /// </summary>
    /// <returns>独立副本。</returns>
    public DatabaseGrant Clone()
    {
        return new DatabaseGrant
        {
            Id = Id,
            PrincipalName = PrincipalName,
            PrincipalKind = PrincipalKind,
            Privileges = Privileges,
            TargetObjectName = TargetObjectName,
            Comment = Comment
        };
    }
}
