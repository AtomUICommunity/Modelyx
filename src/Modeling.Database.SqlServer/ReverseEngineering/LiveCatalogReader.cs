using System.Data.Common;
using Modeling.Application.Contracts;
using Modeling.Database.ReverseEngineering;
using Modeling.Domain.Shared;
using MySqlConnector;
using Npgsql;

namespace Modeling.Database.SqlServer.ReverseEngineering;

/// <summary>仅部署在桌面和服务端的目录驱动入口，浏览器不能指定连接目的地。</summary>
public sealed class LiveCatalogReader : ILiveDatabaseCatalogReader
{
    /// <summary>兼容旧版 SQL Server 调用。</summary>
    public Task<DatabaseCatalogSnapshot> ReadAsync(string credential, string? schema, CancellationToken cancellationToken = default)
        => new SqlServerLiveCatalogReader().ReadAsync(credential, schema, cancellationToken);

    /// <summary>限定内置的只读查询，禁止 MySQL 本地文件导入，不向工作台泄露驱动异常中的敏感信息。</summary>
    public async Task<DatabaseCatalogSnapshot> ReadAsync(DatabaseDialectKind dialect, string credential, string? schema,
        CancellationToken cancellationToken = default)
    {
        if (dialect == DatabaseDialectKind.SqlServer) return await ReadAsync(credential, schema, cancellationToken);
        if (string.IsNullOrWhiteSpace(credential)) throw new InvalidOperationException("请填写数据库连接字符串。");
        try
        {
            await using DbConnection connection = dialect switch
            {
                DatabaseDialectKind.PostgreSql => new NpgsqlConnection(new NpgsqlConnectionStringBuilder(credential)
                    { Pooling = false, IncludeErrorDetail = false }.ConnectionString),
                DatabaseDialectKind.MySql => new MySqlConnection(new MySqlConnectionStringBuilder(credential)
                    { Pooling = false, AllowLoadLocalInfile = false }.ConnectionString),
                _ => throw new NotSupportedException("该方言尚未提供目录驱动。")
            };
            return await new RelationalCatalogSnapshotBuilder().ReadFromConnectionAsync(connection, dialect, schema, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            throw new InvalidOperationException($"无法读取 {dialect} 目录。请检查连接、证书、架构和只读权限。");
        }
    }
}
