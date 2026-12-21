using Modeling.Application.Contracts;
using Modeling.Application.Validation;
using Modeling.Domain.Shared;
using Modeling.Domain.Documents;
using Modeling.Domain.Physical;
using Modeling.Domain.Configuration;

namespace Modeling.Database.Dialects;

/// <summary>
/// 数据库方言 DDL 生成器注册表，按目标方言路由至对应的具体适配器实现。
/// </summary>
public sealed class DdlGeneratorRegistry
{
    private readonly IModelValidator _validator;
    private readonly Dictionary<DatabaseDialectKind, BaseDialectDdlGenerator> _generators;

    /// <summary>
    /// 使用模型校验器初始化并注册内置的全部数据库方言生成器。
    /// </summary>
    /// <param name="validator">共享模型校验器。</param>
    public DdlGeneratorRegistry(IModelValidator validator)
    {
        ArgumentNullException.ThrowIfNull(validator);
        _validator = validator;
        _generators = new Dictionary<DatabaseDialectKind, BaseDialectDdlGenerator>
        {
            [DatabaseDialectKind.SqlServer] = new SqlServerDdlGenerator(validator),
            [DatabaseDialectKind.PostgreSql] = new PostgreSqlDdlGenerator(validator),
            [DatabaseDialectKind.MySql] = new MySqlDdlGenerator(validator),
            [DatabaseDialectKind.SqlAnywhere] = new SqlAnywhereDdlGenerator(validator),
            [DatabaseDialectKind.Oracle] = new OracleDdlGenerator(validator),
            [DatabaseDialectKind.Sqlite] = new SqliteDdlGenerator(validator),
            [DatabaseDialectKind.Db2] = new Db2DdlGenerator(validator),
            [DatabaseDialectKind.SapHana] = new SapHanaDdlGenerator(validator)
        };
    }

    /// <summary>
    /// 获取指定数据库方言对应的 DDL 生成器实例。
    /// </summary>
    /// <param name="dialect">目标数据库方言。</param>
    /// <returns>匹配的 <see cref="IDdlGenerator"/> 实现。</returns>
    /// <exception cref="NotSupportedException">当请求的方言尚未注册适配器时抛出。</exception>
    public IDdlGenerator GetGenerator(DatabaseDialectKind dialect) => Resolve(dialect);

    /// <summary>工作台脚本预览独立使用文件排版，数据库执行仍使用原有生成器。</summary>
    public IDdlGenerator GetPreviewGenerator(DatabaseDialectKind dialect) =>
        dialect == DatabaseDialectKind.SqlServer ? new SqlServerDdlGenerator(_validator, new()) : Resolve(dialect);

    /// <summary>生成实际待写入的脚本。模型检查由工作台按当前规则和对象执行，此处始终检查方言能否完整输出所选定义。</summary>
    public DatabaseScriptResult GenerateScript(ModelDocument document) =>
        document.TargetDialect == DatabaseDialectKind.SqlServer
            ? GenerateScript(document, new SqlServerScriptOptions())
            : Resolve(document.TargetDialect).GenerateScript(document);

    /// <summary>每次文件生成单独使用选定的排版，避免影响其他文档或数据库执行。</summary>
    public DatabaseScriptResult GenerateScript(ModelDocument document, SqlServerScriptOptions options) =>
        document.TargetDialect == DatabaseDialectKind.SqlServer
            ? new SqlServerDdlGenerator(_validator, options).GenerateScript(document)
            : Resolve(document.TargetDialect).GenerateScript(document);

    /// <summary>使用同一方言和配置将物理列渲染为数据库类型，供原生 PDM 交换使用。</summary>
    public string FormatColumnType(DatabaseDialectKind dialect, Column column, DbmsProfile? profile = null)
        => Resolve(dialect).ResolveEffectiveColumnType(column, [], profile);

    /// <summary>解析方言，预览和文件生成共用同一套 SQL 实现。</summary>
    private BaseDialectDdlGenerator Resolve(DatabaseDialectKind dialect)
    {
        if (_generators.TryGetValue(dialect, out var generator))
        {
            return generator;
        }

        throw new NotSupportedException($"尚未注册数据库方言“{dialect}”的 DDL 生成器。");
    }
}
