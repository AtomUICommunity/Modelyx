using System.ComponentModel;
using Modeling.Application.CodeGen;
using Modeling.Application.Diff;
using Modeling.Application.Reporting;
using Modeling.Application.Validation;
using Modeling.Database.Dialects;
using Modeling.Database.Migrations;
using Modeling.Domain.Shared;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Modelyx.Mcp.Models;
using Modelyx.Mcp.Tools.Results;

namespace Modelyx.Mcp.Tools;

/// <summary>将工作台的数据库、报表及代码生成器接入 MCP，生成内容直接返回给调用方。</summary>
internal sealed class GenerationTools(ModelFiles models, IModelValidator validator)
{
    /// <summary>按模型保存的方言和版本生成创建数据库对象的 SQL。</summary>
    /// <param name="path">物理模型相对路径。</param>
    /// <param name="cancellationToken">取消模型加载的请求令牌。</param>
    /// <returns>方言、完整 SQL 及文件加载和生成诊断。</returns>
    [McpServerTool(Name = "generate_ddl", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("根据模型保存的数据库方言和版本生成建库 DDL，返回 SQL 文本和诊断。")]
    public async Task<DdlResult> GenerateDdlAsync(
        [Description("工作区相对 PDM 路径。")] string path,
        CancellationToken cancellationToken = default)
    {
        var model = await models.LoadAsync(path, cancellationToken);
        if (model.Document.Kind != ModelKind.Physical)
        {
            throw new McpException("请提供物理数据模型（PDM）。");
        }

        var result = new DdlGeneratorRegistry(validator).GenerateScript(model.Document);
        return new DdlResult(model.Document.TargetDialect, model.Document.TargetDialectVersion, result.FullScript,
            model.Diagnostics.Concat(result.Diagnostics).ToArray());
    }

    /// <summary>按基线至目标的方向生成工作台支持的物理模型迁移预览。</summary>
    /// <param name="baselinePath">代表当前数据库结构的物理模型文件路径。</param>
    /// <param name="targetPath">代表预期数据库结构的物理模型文件路径。</param>
    /// <param name="strategy">模型对象的匹配策略。</param>
    /// <param name="cancellationToken">取消模型加载的请求令牌。</param>
    /// <returns>可能含需手工补全的 SQL 注释，以及待确认条目数。</returns>
    [McpServerTool(Name = "preview_migration", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("比较同方言的两个 PDM，生成基线到目标的迁移 SQL 预览。部分变更会生成待补全的注释。")]
    public async Task<MigrationPreview> PreviewMigrationAsync(
        [Description("当前结构的相对模型路径。")] string baselinePath,
        [Description("目标结构的相对模型路径。")] string targetPath,
        [Description("对象匹配策略。默认 ByStableId。")] DiffMatchStrategy strategy = DiffMatchStrategy.ByStableId,
        CancellationToken cancellationToken = default)
    {
        var baseline = await models.LoadAsync(baselinePath, cancellationToken);
        var target = await models.LoadAsync(targetPath, cancellationToken);
        var dialect = baseline.Document.TargetDialect;
        if (baseline.Document.Kind != ModelKind.Physical || target.Document.Kind != ModelKind.Physical
            || dialect != target.Document.TargetDialect)
        {
            throw new McpException("迁移预览需要数据库方言相同的两个物理数据模型。");
        }

        var diff = new ModelDiffService().CompareDocuments(baseline.Document, target.Document, strategy, targetPath);
        string sql = new MigrationDdlGenerator().GenerateMigrationScript(baseline.Document, diff, dialect);
        return new MigrationPreview(dialect, sql, diff.PendingCount);
    }

    /// <summary>使用工作台的报表生成器输出完整模型说明及规则校验章节。</summary>
    /// <param name="path">工作区相对模型路径。</param>
    /// <param name="format">目标报表格式。</param>
    /// <param name="cancellationToken">取消模型加载的请求令牌。</param>
    /// <returns>可直接保存的报表文本。</returns>
    [McpServerTool(Name = "generate_model_report", ReadOnly = true, OpenWorld = false)]
    [Description("生成模型规格报表，支持 Markdown、Html 和 Rtf。")]
    public async Task<string> GenerateReportAsync(
        [Description("工作区相对模型路径。")] string path,
        [Description("报表格式，默认 Markdown。")] ReportFormat format = ReportFormat.Markdown,
        CancellationToken cancellationToken = default)
    {
        var model = await models.LoadAsync(path, cancellationToken);
        return new ModelReportGenerator(validator).Generate(model.Document, format);
    }

    /// <summary>从 UML 分类器及关系生成所选编程语言的类型代码。</summary>
    /// <param name="path">包含 UML 分类器的相对模型路径。</param>
    /// <param name="language">输出的目标编程语言。</param>
    /// <param name="cancellationToken">取消模型加载的请求令牌。</param>
    /// <returns>生成的类、接口与枚举源码文本。</returns>
    [McpServerTool(Name = "generate_model_code", ReadOnly = true, OpenWorld = false)]
    [Description("从模型中的 UML 分类器生成 CSharp、Java 或 TypeScript 类型代码。")]
    public async Task<string> GenerateCodeAsync(
        [Description("包含 UML 分类器的工作区相对模型路径。")] string path,
        [Description("目标编程语言。")] TargetCodeLanguage language,
        CancellationToken cancellationToken = default)
    {
        var model = await models.LoadAsync(path, cancellationToken);
        if (model.Document.OomClassifiers.Count == 0)
        {
            throw new McpException("模型没有 UML 分类器。可先将含表的 PDM 转为 OOM。");
        }

        return new OomCodeGenerator().Generate(model.Document, language);
    }

    /// <summary>使用现有 XSD 生成器从 XSM 节点或物理表输出 XML Schema。</summary>
    /// <param name="path">包含 XSM 节点或物理表的模型路径。</param>
    /// <param name="targetNamespace">XSD 的目标命名空间。</param>
    /// <param name="cancellationToken">取消模型加载的请求令牌。</param>
    /// <returns>格式化的 XML Schema 文本。</returns>
    [McpServerTool(Name = "generate_xsd", ReadOnly = true, OpenWorld = false)]
    [Description("从 XSM 生成 XML Schema。如果没有 XSM 节点，则使用 PDM 表。")]
    public async Task<string> GenerateXsdAsync(
        [Description("工作区相对模型路径。")] string path,
        [Description("输出 XML Schema 的目标命名空间。")] string targetNamespace = "urn:modelyx:enterprise:schema",
        CancellationToken cancellationToken = default)
    {
        var model = await models.LoadAsync(path, cancellationToken);
        if (model.Document.XsmItems.Count == 0 && model.Document.Tables.Count == 0)
        {
            throw new McpException("模型没有可用于生成 XSD 的 XSM 节点或物理表。");
        }

        return new XsdSchemaGenerator().GenerateXsd(model.Document, targetNamespace);
    }
}
