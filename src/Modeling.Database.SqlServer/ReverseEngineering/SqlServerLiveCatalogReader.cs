using System.Data;
using Microsoft.Data.SqlClient;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.SqlServer.ReverseEngineering;

/// <summary>
/// 通过微软 SQL Server 驱动将只读目录转换为工作台使用的物理快照。
/// </summary>
public sealed class SqlServerLiveCatalogReader : ILiveDatabaseCatalogReader
{
    /// <inheritdoc />
    public async Task<DatabaseCatalogSnapshot> ReadAsync(
        string connectionString, string? schema, CancellationToken cancellationToken = default)
    {
        try
        {
            SqlConnectionStringBuilder settings = new(connectionString) { PersistSecurityInfo = false };
            if (string.IsNullOrWhiteSpace(settings.DataSource))
            {
                throw new ArgumentException("连接字符串缺少服务器。");
            }

            await using SqlConnection connection = new(settings.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            DatabaseCatalogSnapshot snapshot = new()
            {
                Dialect = DatabaseDialectKind.SqlServer,
                DialectVersion = connection.ServerVersion,
                SourceName = $"SQL Server · {connection.Database}",
                SchemaFilter = string.IsNullOrWhiteSpace(schema) ? null : schema.Trim()
            };
            if (snapshot.SchemaFilter is { Length: > 128 })
            {
                throw new ArgumentException("架构名称超过 SQL Server 的标识符长度。");
            }

            await using SqlCommand command = connection.CreateCommand();
            command.CommandText = SqlServerCatalogQueries.ReadCatalog;
            // 始终把架构名当目录筛选数据，禁止把连接信息或输入拼入查询。
            command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = (object?)snapshot.SchemaFilter ?? DBNull.Value;
            await using SqlDataReader rows = await command.ExecuteReaderAsync(cancellationToken);
            Dictionary<int, Table> tables = await ReadTablesAsync(rows, snapshot, cancellationToken);
            await rows.NextResultAsync(cancellationToken);
            Dictionary<(int TableId, int ColumnId), Column> columns =
                await ReadColumnsAsync(rows, tables, snapshot, cancellationToken);
            await rows.NextResultAsync(cancellationToken);
            Dictionary<(int TableId, int IndexId), TableKey> keys =
                await ReadIndexesAsync(rows, tables, columns, snapshot, cancellationToken);
            await rows.NextResultAsync(cancellationToken);
            await ReadForeignKeysAsync(rows, tables, columns, keys, snapshot, cancellationToken);
            return snapshot;
        }
        catch (SqlException error)
        {
            // 驱动异常文本可能包含服务器返回的登录信息，不把它放进模型诊断或工作台状态。
            throw new InvalidOperationException($"无法连接 SQL Server 或读取数据库目录（错误 {error.Number}）。请核对连接配置和目录访问权限。");
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("SQL Server 连接字符串或架构名称格式无效。");
        }
    }

    /// <summary>
    /// 从表目录构造基础 PDM 对象，并建立对象编号索引用于绑定子项。
    /// </summary>
    /// <param name="rows">表目录结果集。</param>
    /// <param name="snapshot">持有表与架构集合的当前快照。</param>
    /// <param name="cancellationToken">取消目录读取的标记。</param>
    /// <returns>按 SQL Server 对象编号索引的表定义。</returns>
    private static async Task<Dictionary<int, Table>> ReadTablesAsync(
        SqlDataReader rows, DatabaseCatalogSnapshot snapshot, CancellationToken cancellationToken)
    {
        Dictionary<int, Table> tables = [];
        while (await rows.ReadAsync(cancellationToken))
        {
            string name = rows.GetString(2);
            Table table = new()
            {
                Schema = rows.GetString(1),
                Code = name,
                DisplayName = name,
                Comment = rows.IsDBNull(3) ? string.Empty : rows.GetString(3)
            };
            tables.Add(rows.GetInt32(0), table);
            snapshot.Tables.Add(table);
        }

        snapshot.Schemas = snapshot.Tables.Select(table => table.Schema).Distinct(StringComparer.Ordinal).ToList();
        return tables;
    }

    /// <summary>
    /// 读取并按物理顺序向表添加列，为索引和外键建立列编号映射。
    /// </summary>
    /// <param name="rows">列目录结果集。</param>
    /// <param name="tables">已读取的表索引。</param>
    /// <param name="snapshot">保存类型与列属性诊断的快照。</param>
    /// <param name="cancellationToken">取消目录读取的标记。</param>
    /// <returns>由表编号和列编号组成的定位索引。</returns>
    private static async Task<Dictionary<(int TableId, int ColumnId), Column>> ReadColumnsAsync(
        SqlDataReader rows, Dictionary<int, Table> tables, DatabaseCatalogSnapshot snapshot, CancellationToken cancellationToken)
    {
        Dictionary<(int, int), Column> columns = [];
        while (await rows.ReadAsync(cancellationToken))
        {
            int tableId = rows.GetInt32(0);
            if (tables.TryGetValue(tableId, out Table? table))
            {
                Column column = SqlServerCatalogColumn.Read(rows, table, snapshot.Diagnostics);
                table.Columns.Add(column);
                columns.Add((tableId, rows.GetInt32(1)), column);
            }
        }

        return columns;
    }

    /// <summary>
    /// 区分键约束和排序索引，按键列序号组成完整定义。
    /// </summary>
    /// <param name="rows">索引及其成员结果集。</param>
    /// <param name="tables">本次读取的表索引。</param>
    /// <param name="columns">将目录列编号映射到物理列的索引。</param>
    /// <param name="snapshot">接收无法重建的索引诊断。</param>
    /// <param name="cancellationToken">取消目录读取的标记。</param>
    /// <returns>供外键绑定的目标键索引。</returns>
    private static async Task<Dictionary<(int TableId, int IndexId), TableKey>> ReadIndexesAsync(
        SqlDataReader rows, Dictionary<int, Table> tables, Dictionary<(int, int), Column> columns,
        DatabaseCatalogSnapshot snapshot, CancellationToken cancellationToken)
    {
        Dictionary<(int, int), TableKey> keys = [];
        (int, int)? current = null;
        TableKey? key = null;
        TableIndex? index = null;
        bool reportedDetails = false;
        while (await rows.ReadAsync(cancellationToken))
        {
            int tableId = rows.GetInt32(0);
            if (!tables.TryGetValue(tableId, out Table? table))
            {
                continue;
            }

            var identity = (tableId, rows.GetInt32(1));
            if (current != identity)
            {
                current = identity;
                key = null;
                index = null;
                reportedDetails = false;
                string name = rows.GetString(2);
                if (rows.GetInt32(3) is not (1 or 2) || rows.GetBoolean(7) || rows.GetBoolean(8))
                {
                    snapshot.Diagnostics.Add(new ModelDiagnostic("SQLCAT104", DiagnosticSeverity.Warning,
                        $"已跳过“{table.GetQualifiedCode()}”上的索引“{name}”。索引已禁用、含过滤条件或属于尚未映射的存储类型。", table.Id));
                }
                else if (rows.GetBoolean(5) || rows.GetBoolean(6))
                {
                    key = new TableKey { Name = name, IsPrimary = rows.GetBoolean(5) };
                    table.Keys.Add(key);
                    keys.Add(identity, key);
                }
                else
                {
                    index = new TableIndex { Name = name, IsUnique = rows.GetBoolean(4) };
                    table.Indexes.Add(index);
                }
            }

            if ((key is null && index is null) || rows.IsDBNull(10))
            {
                continue;
            }
            if (rows.GetInt32(10) > 0 && columns.TryGetValue((tableId, rows.GetInt32(9)), out Column? column))
            {
                key?.ColumnIds.Add(column.Id);
                index?.Columns.Add(new IndexColumn
                {
                    ColumnId = column.Id,
                    Direction = rows.GetBoolean(11) ? IndexSortDirection.Descending : IndexSortDirection.Ascending
                });
            }
            if (!reportedDetails && (rows.GetBoolean(12) || (key is not null && rows.GetBoolean(11))))
            {
                reportedDetails = true;
                snapshot.Diagnostics.Add(new ModelDiagnostic("SQLCAT105", DiagnosticSeverity.Warning,
                    $"索引或键“{rows.GetString(2)}”含附加列或降序键列，当前模型只保留可生成的键结构。", table.Id));
            }
        }

        return keys;
    }

    /// <summary>
    /// 根据外键编号聚合有序列配对，绑定快照中的主键或唯一约束。
    /// </summary>
    /// <param name="rows">物理外键与列配对结果集。</param>
    /// <param name="tables">快照中的表索引。</param>
    /// <param name="columns">快照中的列索引。</param>
    /// <param name="keys">按后备索引编号定位的候选键。</param>
    /// <param name="snapshot">接收外键和范围或能力诊断的快照。</param>
    /// <param name="cancellationToken">取消目录读取的标记。</param>
    private static async Task ReadForeignKeysAsync(
        SqlDataReader rows, Dictionary<int, Table> tables, Dictionary<(int, int), Column> columns,
        Dictionary<(int, int), TableKey> keys, DatabaseCatalogSnapshot snapshot, CancellationToken cancellationToken)
    {
        int? current = null;
        ForeignKey? foreignKey = null;
        while (await rows.ReadAsync(cancellationToken))
        {
            int id = rows.GetInt32(0);
            int childId = rows.GetInt32(2);
            int parentId = rows.GetInt32(3);
            if (current != id)
            {
                current = id;
                string name = rows.GetString(1);
                foreignKey = null;
                if (tables.TryGetValue(childId, out Table? child)
                    && tables.TryGetValue(parentId, out Table? parent)
                    && keys.TryGetValue((parentId, rows.GetInt32(4)), out TableKey? key)
                    && !rows.GetBoolean(9) && !rows.GetBoolean(10))
                {
                    foreignKey = new ForeignKey
                    {
                        ConstraintName = name,
                        DisplayName = name,
                        ChildTableId = child.Id,
                        ParentTableId = parent.Id,
                        TargetKeyId = key.Id,
                        UpdateAction = MapAction(rows.GetInt32(5)),
                        DeleteAction = MapAction(rows.GetInt32(6))
                    };
                    snapshot.ForeignKeys.Add(foreignKey);
                }
                else
                {
                    snapshot.Diagnostics.Add(new ModelDiagnostic("SQLCAT106", DiagnosticSeverity.Warning,
                        $"已跳过外键“{name}”。引用端点超出读取范围、目标为独立唯一索引，或约束已禁用或未经验证。"));
                }
            }

            if (foreignKey is not null)
            {
                if (!columns.TryGetValue((childId, rows.GetInt32(7)), out Column? childColumn)
                    || !columns.TryGetValue((parentId, rows.GetInt32(8)), out Column? parentColumn))
                {
                    snapshot.Diagnostics.Add(new ModelDiagnostic("SQLCAT107", DiagnosticSeverity.Warning,
                        $"读取期间外键“{foreignKey.ConstraintName}”的列目录发生变化，已跳过此关系。"));
                    snapshot.ForeignKeys.Remove(foreignKey);
                    foreignKey = null;
                    continue;
                }

                foreignKey.ColumnPairs.Add(new ForeignKeyColumnPair
                {
                    ChildColumnId = childColumn.Id,
                    ParentColumnId = parentColumn.Id
                });
            }
        }
    }

    /// <summary>
    /// 把 SQL Server 目录的引用动作编码转换为模型枚举。
    /// </summary>
    /// <param name="action">目录报告的动作整数。</param>
    /// <returns>对应的引用动作，默认值为无操作。</returns>
    private static ReferentialAction MapAction(int action) => action switch
    {
        1 => ReferentialAction.Cascade,
        2 => ReferentialAction.SetNull,
        3 => ReferentialAction.SetDefault,
        _ => ReferentialAction.NoAction
    };
}
