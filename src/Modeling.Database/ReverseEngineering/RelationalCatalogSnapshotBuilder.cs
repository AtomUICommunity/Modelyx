using System.Data;
using System.Data.Common;
using Modeling.Application.Contracts;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 多方言关系型数据库实时目录快照构建器，支持将 PostgreSQL / MySQL 等系统目录元数据行或标准 ADO.NET 只读连接映射为 <see cref="DatabaseCatalogSnapshot"/>。
/// </summary>
public sealed class RelationalCatalogSnapshotBuilder
{
    /// <summary>
    /// 初始化多方言目录快照构建器实例。
    /// </summary>
    public RelationalCatalogSnapshotBuilder()
    {
    }

    /// <summary>
    /// 通过标准 ADO.NET <see cref="DbConnection"/> 执行只读系统目录查询并组装目标方言的数据库目录快照。
    /// </summary>
    /// <param name="connection">已打开或可打开的只读数据库连接。</param>
    /// <param name="dialect">目标数据库方言（支持 <see cref="DatabaseDialectKind.PostgreSql"/> 与 <see cref="DatabaseDialectKind.MySql"/>）。</param>
    /// <param name="schemaFilter">可选架构过滤名称。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>完整数据库目录快照。</returns>
    public async Task<DatabaseCatalogSnapshot> ReadFromConnectionAsync(
        DbConnection connection,
        DatabaseDialectKind dialect,
        string? schemaFilter = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        (string tablesSql, string colsSql, string keysSql, string idxSql, string fkSql) = dialect switch
        {
            DatabaseDialectKind.PostgreSql => (
                PostgreSqlCatalogQueries.TablesSql,
                PostgreSqlCatalogQueries.ColumnsSql,
                PostgreSqlCatalogQueries.KeysSql,
                PostgreSqlCatalogQueries.IndexesSql,
                PostgreSqlCatalogQueries.ForeignKeysSql),
            DatabaseDialectKind.MySql => (
                MySqlCatalogQueries.TablesSql,
                MySqlCatalogQueries.ColumnsSql,
                MySqlCatalogQueries.KeysSql,
                MySqlCatalogQueries.IndexesSql,
                MySqlCatalogQueries.ForeignKeysSql),
            _ => throw new NotSupportedException($"暂不支持通过通用目录读取器直连方言 {dialect}。")
        };

        List<CatalogTableMetadataRow> tables = await QueryAsync(connection, tablesSql, schemaFilter,
            r => new CatalogTableMetadataRow(r.GetString(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2)), cancellationToken);

        List<CatalogColumnMetadataRow> columns = await QueryAsync(connection, colsSql, schemaFilter,
            r => new CatalogColumnMetadataRow(
                r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.IsDBNull(4) ? null : Convert.ToInt32(r.GetValue(4)),
                r.IsDBNull(5) ? null : Convert.ToInt32(r.GetValue(5)),
                r.IsDBNull(6) ? null : Convert.ToInt32(r.GetValue(6)),
                Convert.ToBoolean(r.GetValue(7)),
                Convert.ToBoolean(r.GetValue(8)),
                r.IsDBNull(9) ? null : r.GetString(9),
                Convert.ToInt32(r.GetValue(10)),
                r.FieldCount > 11 && !r.IsDBNull(11) ? r.GetString(11) : null), cancellationToken);

        List<CatalogKeyMetadataRow> keys = await QueryAsync(connection, keysSql, schemaFilter,
            r => new CatalogKeyMetadataRow(r.GetString(0), r.GetString(1), r.GetString(2),
                Convert.ToBoolean(r.GetValue(3)), r.GetString(4), Convert.ToInt32(r.GetValue(5))), cancellationToken);

        List<CatalogIndexMetadataRow> indexes = await QueryAsync(connection, idxSql, schemaFilter,
            r => new CatalogIndexMetadataRow(r.GetString(0), r.GetString(1), r.GetString(2),
                Convert.ToBoolean(r.GetValue(3)), r.GetString(4), Convert.ToBoolean(r.GetValue(5)), Convert.ToInt32(r.GetValue(6))), cancellationToken);

        List<CatalogForeignKeyMetadataRow> fks = await QueryAsync(connection, fkSql, schemaFilter,
            r => new CatalogForeignKeyMetadataRow(
                r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                r.GetString(4), r.GetString(5), r.GetString(6),
                r.IsDBNull(7) ? null : r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8),
                Convert.ToInt32(r.GetValue(9))), cancellationToken);

        return BuildSnapshot(dialect, $"{dialect} ({connection.Database})", schemaFilter, tables, columns, keys, indexes, fks);
    }

    /// <summary>
    /// 将标准化的系统目录元数据行集合组装为领域层的 <see cref="DatabaseCatalogSnapshot"/>（支持离线测试与远程代理调用）。
    /// </summary>
    /// <param name="dialect">数据库方言。</param>
    /// <param name="sourceName">来源展示名称。</param>
    /// <param name="schemaFilter">可选架构过滤名称。</param>
    /// <param name="tableRows">表元数据行。</param>
    /// <param name="columnRows">列元数据行。</param>
    /// <param name="keyRows">键约束元数据行。</param>
    /// <param name="indexRows">索引元数据行。</param>
    /// <param name="foreignKeyRows">外键配对元数据行。</param>
    /// <returns>完整组装的数据库目录快照。</returns>
    public DatabaseCatalogSnapshot BuildSnapshot(
        DatabaseDialectKind dialect,
        string sourceName,
        string? schemaFilter,
        IReadOnlyList<CatalogTableMetadataRow> tableRows,
        IReadOnlyList<CatalogColumnMetadataRow> columnRows,
        IReadOnlyList<CatalogKeyMetadataRow> keyRows,
        IReadOnlyList<CatalogIndexMetadataRow> indexRows,
        IReadOnlyList<CatalogForeignKeyMetadataRow> foreignKeyRows)
    {
        StringComparer comparer = dialect == DatabaseDialectKind.PostgreSql
            ? StringComparer.Ordinal
            : StringComparer.OrdinalIgnoreCase;

        DatabaseCatalogSnapshot snapshot = new()
        {
            Dialect = dialect,
            SourceName = sourceName,
            SchemaFilter = schemaFilter
        };

        Dictionary<string, Table> tableMap = new(comparer);
        foreach (CatalogTableMetadataRow row in tableRows)
        {
            Table table = new()
            {
                Schema = row.Schema,
                Code = row.TableName,
                DisplayName = row.TableName,
                Comment = row.Comment ?? string.Empty
            };
            snapshot.Tables.Add(table);
            tableMap[TableKey(row.Schema, row.TableName)] = table;
        }

        // 组装有序列集合
        foreach (CatalogColumnMetadataRow colRow in columnRows.OrderBy(c => c.OrdinalPosition))
        {
            if (!tableMap.TryGetValue(TableKey(colRow.Schema, colRow.TableName), out Table? table)) continue;
            (LogicalDataType logicalType, int? length, int? precision, int? scale) = MapNativeType(dialect, colRow.DataType, colRow.MaxLength, colRow.Precision, colRow.Scale);
            table.Columns.Add(new Column
            {
                Code = colRow.ColumnName,
                DisplayName = colRow.ColumnName,
                LogicalType = logicalType,
                Length = length,
                Precision = precision,
                Scale = scale,
                IsNullable = colRow.IsNullable,
                IsIdentity = colRow.IsIdentity,
                DefaultValue = colRow.DefaultValue,
                Comment = colRow.Comment ?? string.Empty
            });
        }

        // 组装主键与唯一约束
        foreach (var group in keyRows.GroupBy(k => (k.Schema, k.TableName, k.ConstraintName, k.IsPrimary)))
        {
            if (!tableMap.TryGetValue(TableKey(group.Key.Schema, group.Key.TableName), out Table? table)) continue;
            TableKey key = new() { Name = group.Key.ConstraintName, IsPrimary = group.Key.IsPrimary };
            foreach (CatalogKeyMetadataRow member in group.OrderBy(m => m.OrdinalPosition))
            {
                Column? col = table.Columns.FirstOrDefault(c => comparer.Equals(c.Code, member.ColumnName));
                if (col is not null) key.ColumnIds.Add(col.Id);
            }
            if (key.ColumnIds.Count > 0) table.Keys.Add(key);
        }

        // 组装物理索引
        foreach (var group in indexRows.GroupBy(i => (i.Schema, i.TableName, i.IndexName, i.IsUnique)))
        {
            if (!tableMap.TryGetValue(TableKey(group.Key.Schema, group.Key.TableName), out Table? table)) continue;
            TableIndex idx = new() { Name = group.Key.IndexName, IsUnique = group.Key.IsUnique };
            foreach (CatalogIndexMetadataRow member in group.OrderBy(m => m.OrdinalPosition))
            {
                Column? col = table.Columns.FirstOrDefault(c => comparer.Equals(c.Code, member.ColumnName));
                if (col is not null)
                {
                    idx.Columns.Add(new IndexColumn
                    {
                        ColumnId = col.Id,
                        Direction = member.IsDescending ? IndexSortDirection.Descending : IndexSortDirection.Ascending
                    });
                }
            }
            if (idx.Columns.Count > 0) table.Indexes.Add(idx);
        }

        // 组装外键约束
        foreach (var group in foreignKeyRows.GroupBy(f => (f.ConstraintName, f.ChildSchema, f.ChildTable, f.ParentSchema, f.ParentTable)))
        {
            if (!tableMap.TryGetValue(TableKey(group.Key.ChildSchema, group.Key.ChildTable), out Table? child)
                || !tableMap.TryGetValue(TableKey(group.Key.ParentSchema, group.Key.ParentTable), out Table? parent))
            {
                continue;
            }

            List<CatalogForeignKeyMetadataRow> ordered = group.OrderBy(m => m.OrdinalPosition).ToList();
            List<ForeignKeyColumnPair> pairs = [];
            foreach (CatalogForeignKeyMetadataRow pairRow in ordered)
            {
                Column? childCol = child.Columns.FirstOrDefault(c => comparer.Equals(c.Code, pairRow.ChildColumn));
                Column? parentCol = parent.Columns.FirstOrDefault(c => comparer.Equals(c.Code, pairRow.ParentColumn));
                if (childCol is not null && parentCol is not null)
                {
                    pairs.Add(new ForeignKeyColumnPair { ParentColumnId = parentCol.Id, ChildColumnId = childCol.Id });
                }
            }

            if (pairs.Count == 0) continue;
            TableKey? targetKey = parent.Keys.FirstOrDefault(k =>
                k.ColumnIds.Count == pairs.Count && k.ColumnIds.SequenceEqual(pairs.Select(p => p.ParentColumnId)))
                ?? parent.GetPrimaryKey();
            TableIndex? targetUniqueIdx = targetKey is null
                ? parent.Indexes.FirstOrDefault(i => i.IsUnique && i.Columns.Count == pairs.Count
                    && i.Columns.Select(c => c.ColumnId).SequenceEqual(pairs.Select(p => p.ParentColumnId)))
                : null;

            snapshot.ForeignKeys.Add(new ForeignKey
            {
                ConstraintName = group.Key.ConstraintName,
                DisplayName = group.Key.ConstraintName,
                ParentTableId = parent.Id,
                ChildTableId = child.Id,
                TargetKeyId = targetKey?.Id ?? string.Empty,
                TargetIndexId = targetUniqueIdx?.Id,
                ColumnPairs = pairs,
                UpdateAction = ParseReferentialAction(ordered[0].UpdateRule),
                DeleteAction = ParseReferentialAction(ordered[0].DeleteRule)
            });
        }

        if (snapshot.Tables.Count == 0)
        {
            snapshot.Diagnostics.Add(new ModelDiagnostic("CAT001", DiagnosticSeverity.Info,
                $"在 {sourceName} 中未读取到符合筛选条件的物理表。"));
        }

        return snapshot;
    }

    /// <summary>
    /// 执行参数化只读目录 SQL 并将结果集映射为强类型元数据行集合。
    /// </summary>
    /// <typeparam name="T">结果行类型。</typeparam>
    /// <param name="connection">数据库连接。</param>
    /// <param name="sql">只读目录查询语句。</param>
    /// <param name="schemaFilter">可选架构参数。</param>
    /// <param name="map">单行映射委托。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>结果行列表。</returns>
    private static async Task<List<T>> QueryAsync<T>(
        DbConnection connection,
        string sql,
        string? schemaFilter,
        Func<DbDataReader, T> map,
        CancellationToken cancellationToken)
    {
        List<T> rows = [];
        await using DbCommand cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        DbParameter param = cmd.CreateParameter();
        param.ParameterName = "@schemaFilter";
        param.DbType = System.Data.DbType.String;
        param.Value = string.IsNullOrWhiteSpace(schemaFilter) ? DBNull.Value : schemaFilter;
        cmd.Parameters.Add(param);

        await using DbDataReader reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    /// <summary>
    /// 将 PostgreSQL / MySQL 物理类型字符串映射为跨方言 <see cref="LogicalDataType"/> 及长度/精度参数。
    /// </summary>
    /// <param name="dialect">数据库方言。</param>
    /// <param name="nativeType">原生类型名称。</param>
    /// <param name="maxLength">字符或二进制长度。</param>
    /// <param name="precision">数值精度。</param>
    /// <param name="scale">小数位数。</param>
    /// <returns>规范化的逻辑类型与参数。</returns>
    private static (LogicalDataType Type, int? Length, int? Precision, int? Scale) MapNativeType(
        DatabaseDialectKind dialect,
        string nativeType,
        int? maxLength,
        int? precision,
        int? scale)
    {
        string lower = nativeType.Trim().ToLowerInvariant();
        return lower switch
        {
            "int8" or "bigint" or "bigserial" => (LogicalDataType.BigInteger, null, null, null),
            "int2" or "smallint" or "smallserial" => (LogicalDataType.SmallInteger, null, null, null),
            "int4" or "int" or "integer" or "serial" or "mediumint" => (LogicalDataType.Integer, null, null, null),
            "bool" or "boolean" or "bit" => (LogicalDataType.Boolean, null, null, null),
            "tinyint" => precision == 1 ? (LogicalDataType.Boolean, null, null, null) : (LogicalDataType.SmallInteger, null, null, null),
            "numeric" or "decimal" => (LogicalDataType.Decimal, null, precision ?? 18, scale ?? 2),
            "float4" or "float8" or "real" or "double" or "double precision" or "float" => (LogicalDataType.Double, null, null, null),
            "varchar" or "character varying" => (LogicalDataType.VarChar, maxLength is > 0 ? maxLength : 255, null, null),
            "bpchar" or "char" or "character" => (LogicalDataType.Char, maxLength is > 0 ? maxLength : 1, null, null),
            "text" or "longtext" or "mediumtext" or "tinytext" => (LogicalDataType.Text, null, null, null),
            "date" => (LogicalDataType.Date, null, null, null),
            "timestamp" or "timestamptz" or "datetime" => (LogicalDataType.DateTime, null, null, null),
            "uuid" => (LogicalDataType.Guid, null, null, null),
            "json" or "jsonb" => (LogicalDataType.Json, null, null, null),
            "bytea" or "blob" or "longblob" or "varbinary" or "binary" => (LogicalDataType.Binary, maxLength, null, null),
            _ => dialect == DatabaseDialectKind.PostgreSql && lower.StartsWith("varchar", StringComparison.Ordinal)
                ? (LogicalDataType.VarChar, maxLength ?? 255, null, null)
                : (LogicalDataType.VarChar, maxLength ?? 255, null, null)
        };
    }

    /// <summary>
    /// 解析系统目录中的引用完整性规则文本。
    /// </summary>
    /// <param name="rule">规则字符串（如 <c>CASCADE</c>、<c>SET NULL</c>）。</param>
    /// <returns>对应的 <see cref="ReferentialAction"/>。</returns>
    private static ReferentialAction ParseReferentialAction(string? rule) => (rule ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "CASCADE" => ReferentialAction.Cascade,
        "SET NULL" => ReferentialAction.SetNull,
        "RESTRICT" => ReferentialAction.Restrict,
        "SET DEFAULT" => ReferentialAction.SetDefault,
        _ => ReferentialAction.NoAction
    };

    /// <summary>构造表查找复合键。</summary>
    private static string TableKey(string schema, string tableName) => $"{schema}\0{tableName}";
}
