using Modeling.Domain.Shared;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义从数据库连接只读获取物理结构快照的应用层端口。
/// </summary>
public interface ILiveDatabaseCatalogReader
{
    /// <summary>按显式选择的数据库类型路由，旧版读取器只接受 SQL Server。</summary>
    Task<DatabaseCatalogSnapshot> ReadAsync(DatabaseDialectKind dialect, string credential, string? schema, CancellationToken cancellationToken = default)
        => dialect == DatabaseDialectKind.SqlServer ? ReadAsync(credential, schema, cancellationToken)
            : throw new NotSupportedException("当前读取器不支持所选数据库。");

    /// <summary>
    /// 读取指定数据库中可见的表、列、键、索引和引用。
    /// </summary>
    /// <param name="credential">当次读取使用的连接字符串或目录网关密钥，不写入快照。</param>
    /// <param name="schema">可选的架构名称，空值表示所有可读架构。</param>
    /// <param name="cancellationToken">取消连接或目录查询的标记。</param>
    /// <returns>供模型比较使用的快照与不支持项的诊断。</returns>
    Task<DatabaseCatalogSnapshot> ReadAsync(string credential, string? schema, CancellationToken cancellationToken = default);
}
