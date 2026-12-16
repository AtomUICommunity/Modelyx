namespace Modeling.Database.ReverseEngineering;

/// <summary>
/// 表示从关系型数据库系统目录（<c>information_schema</c> / <c>pg_catalog</c>）读取的单张物理表元数据行。
/// </summary>
/// <param name="Schema">架构或数据库名称。</param>
/// <param name="TableName">物理表标识符。</param>
/// <param name="Comment">可选表注释。</param>
public sealed record CatalogTableMetadataRow(string Schema, string TableName, string? Comment = null);
