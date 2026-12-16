using System.Text.Json.Serialization;
using Modeling.Application.Diagnostics;
using Modeling.Domain.Physical;
using Modeling.Domain.Shared;

namespace Modeling.Application.Contracts;

/// <summary>
/// 表示从数据库只读目录查询或 SQL DDL 脚本逆向解析得到的统一数据库目录快照。
/// 连接字符串与认证凭据独立管理，不存储于本快照中。
/// </summary>
public sealed class DatabaseCatalogSnapshot
{
    /// <summary>
    /// 初始化数据库目录快照实例。
    /// </summary>
    public DatabaseCatalogSnapshot()
    {
    }

    /// <summary>
    /// 获取或设置快照来源的数据库方言。
    /// </summary>
    public DatabaseDialectKind Dialect { get; set; } = DatabaseDialectKind.SqlServer;

    /// <summary>
    /// 获取或设置快照来源的数据库版本文本。
    /// </summary>
    public string DialectVersion { get; set; } = "2022";

    /// <summary>
    /// 获取或设置来源数据库或脚本显示名称。
    /// </summary>
    public string SourceName { get; set; } = string.Empty;

    /// <summary>
    /// 获取或设置目录显式限制的架构名。为空时按完整快照比较，筛选时保留其他架构及跨边界关系。
    /// </summary>
    [JsonRequired]
    public string? SchemaFilter { get; set; }

    /// <summary>
    /// 获取或设置提取到的架构名称集合。
    /// </summary>
    public List<string> Schemas { get; set; } = [];

    /// <summary>
    /// 获取或设置提取到的物理表集合（保留原始列顺序、主键、唯一约束与物理索引）。
    /// </summary>
    [JsonRequired]
    public List<Table> Tables { get; set; } = [];

    /// <summary>
    /// 获取或设置提取到的外键关系集合（含复合列配对顺序及更新/删除规则）。
    /// </summary>
    [JsonRequired]
    public List<ForeignKey> ForeignKeys { get; set; } = [];

    /// <summary>
    /// 获取或设置逆向读取过程中记录的缺失能力、跳过对象或语法警告诊断。
    /// </summary>
    public List<ModelDiagnostic> Diagnostics { get; set; } = [];
}
