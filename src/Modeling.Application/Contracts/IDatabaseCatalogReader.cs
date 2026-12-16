using Modeling.Domain.Shared;

namespace Modeling.Application.Contracts;

/// <summary>
/// 定义数据库目录逆向读取边界，支持跨平台 SQL DDL 脚本逆向解析与统一目录快照构造。
/// </summary>
public interface IDatabaseCatalogReader
{
    /// <summary>
    /// 从标准 SQL DDL 脚本逆向解析数据库目录快照（桌面端与 WASM 浏览器端均可离线运行）。
    /// </summary>
    /// <param name="sqlScript">包含 CREATE TABLE / INDEX / ALTER TABLE ADD CONSTRAINT 等语句的 SQL 脚本。</param>
    /// <param name="dialect">脚本对应的数据库方言。</param>
    /// <param name="sourceName">来源脚本名称，用于差异比较与诊断展示。</param>
    /// <returns>解析得到的统一数据库目录快照。</returns>
    DatabaseCatalogSnapshot ParseFromSqlScript(string sqlScript, DatabaseDialectKind dialect, string sourceName);
}
