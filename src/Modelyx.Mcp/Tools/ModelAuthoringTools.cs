using System.ComponentModel;
using System.Text.Json.Nodes;
using Modeling.Application.Transform;
using Modeling.Database.ReverseEngineering;
using Modeling.Domain.Diagrams;
using Modeling.Domain.Documents;
using Modeling.Domain.Shared;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Modelyx.Mcp.Models;
using Modelyx.Mcp.Tools.Results;

namespace Modelyx.Mcp.Tools;

/// <summary>通过模型解析器、转换器和 SQL 逆向解析器创建可用工作台打开的新文件。</summary>
internal sealed class ModelAuthoringTools(ModelFiles models)
{
    /// <summary>将客户端提交的完整模型 JSON 解析并保存为新的原生文件。</summary>
    /// <param name="outputPath">工作区内尚不存在的 JSON 路径。</param>
    /// <param name="model">用原生 Modelyx 文档结构编写的模型。</param>
    /// <param name="cancellationToken">保存完成前可用于中止请求的令牌。</param>
    /// <returns>新模型路径、元数据及解析诊断。</returns>
    [McpServerTool(Name = "save_model", ReadOnly = false, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("校验提交的 Modelyx JSON 文档结构并保存为新的 .json 模型文件。输出路径必须可新建。")]
    public Task<WrittenModel> SaveModelAsync(
        [Description("工作区内尚不存在的 .json 路径。")] string outputPath,
        [Description("完整 Modelyx 模型 JSON 对象，包含 displayName、kind 和相应对象集合。")] JsonObject model,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return SaveAsync(outputPath, models.ParseJson(model.ToJsonString()), cancellationToken);
    }

    /// <summary>将现有模型转换后另存为新的 Modelyx JSON，转换保留工作台生成的来源对象引用。</summary>
    /// <param name="path">工作区相对源模型路径。</param>
    /// <param name="outputPath">工作区内尚不存在的 JSON 路径。</param>
    /// <param name="conversion">可选的工作台正向转换步骤。</param>
    /// <param name="cancellationToken">取消加载或发布前写入的请求令牌。</param>
    /// <returns>新模型路径、模型类别、集合数量及源文件诊断。</returns>
    [McpServerTool(Name = "convert_model", ReadOnly = false, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("将受支持的源文件另存为 Modelyx JSON。可执行 CDM → LDM、LDM → PDM、PDM → OOM，并保留血缘。")]
    public async Task<WrittenModel> ConvertAsync(
        [Description("源模型相对路径。")] string path,
        [Description("工作区内尚不存在的 .json 目标路径。")] string outputPath,
        [Description("转换步骤。Normalize 仅另存为原生 JSON。")] ModelConversion conversion = ModelConversion.Normalize,
        CancellationToken cancellationToken = default)
    {
        var source = await models.LoadAsync(path, cancellationToken);
        var document = source.Document;
        if (conversion != ModelConversion.Normalize)
        {
            (document, ModelKind kind) = conversion switch
            {
                ModelConversion.ConceptualToLogical when document.ConceptualEntities.Count > 0 =>
                    (new ConceptualToLogicalTransformer().Transform(document), ModelKind.Logical),
                ModelConversion.LogicalToPhysical when document.LogicalEntities.Count > 0 =>
                    (new LogicalToPhysicalTransformer().Transform(document), ModelKind.Physical),
                ModelConversion.PhysicalToOom when document.Tables.Count > 0 =>
                    (new PhysicalToOomTransformer().Transform(document), ModelKind.ObjectOriented),
                _ => throw new McpException("源模型缺少所选转换需要的实体或物理表。")
            };

            // 转换结果作为独立文档打开，沿用对象血缘但分配新的文档标识，避免与源模型在工作区混淆。
            document.Id = Guid.NewGuid().ToString("N");
            document.Kind = kind;
            document.NativeModelXml = null;
            document.DefaultDiagramId = document.Diagrams.FirstOrDefault(diagram => diagram.Kind == (kind switch
            {
                ModelKind.Logical => DiagramKind.LogicalEr,
                ModelKind.Physical => DiagramKind.PhysicalEr,
                _ => DiagramKind.UmlClass
            }))?.Id;
        }

        return await SaveAsync(outputPath, source with { Document = document }, cancellationToken);
    }

    /// <summary>以静态解析方式将建表 SQL 转为新的原生物理数据模型。</summary>
    /// <param name="sql">包含建表或约束定义的 SQL 文本。</param>
    /// <param name="outputPath">工作区内尚不存在的 JSON 路径。</param>
    /// <param name="dialect">脚本采用的目标数据库方言。</param>
    /// <param name="cancellationToken">取消解析前检查及发布前写入的请求令牌。</param>
    /// <returns>新 PDM 路径、对象数量以及逆向解析诊断。</returns>
    [McpServerTool(Name = "import_sql", ReadOnly = false, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("用 Modelyx 的 SQL 逆向解析器读取 DDL 文本，并把识别到的表、列和外键保存为新的 PDM JSON。")]
    public Task<WrittenModel> ImportSqlAsync(
        [Description("建表和约束 SQL 文本。")] string sql,
        [Description("工作区内尚不存在的 .json 目标路径。")] string outputPath,
        [Description("SQL 方言，默认 SqlServer。")] DatabaseDialectKind dialect = DatabaseDialectKind.SqlServer,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string name = Path.GetFileNameWithoutExtension(outputPath);
        var snapshot = new SqlScriptCatalogReader().ParseFromSqlScript(sql, dialect, name);
        if (snapshot.Tables.Count == 0)
        {
            throw new McpException("SQL 中没有识别到建表定义。请检查是否提供了 CREATE TABLE 语句，以及所选方言是否正确。");
        }

        var model = new ModelDocument
        {
            DisplayName = name,
            Kind = ModelKind.Physical,
            TargetDialect = snapshot.Dialect,
            TargetDialectVersion = DatabaseDialectDefaults.Version(snapshot.Dialect),
            Schemas = snapshot.Schemas,
            Tables = snapshot.Tables,
            ForeignKeys = snapshot.ForeignKeys
        };
        return SaveAsync(outputPath, new LoadedModel(model, snapshot.Diagnostics, IsFutureVersion: false), cancellationToken);
    }

    /// <summary>提交新模型文件并返回后续工具所需的路径和摘要。</summary>
    /// <param name="path">待创建的 JSON 相对路径。</param>
    /// <param name="model">已加载、转换或逆向生成的模型及诊断。</param>
    /// <param name="cancellationToken">用于取消发布之前操作的请求令牌。</param>
    /// <returns>持久化成功后的文件路径、模型标识及集合数量。</returns>
    private async Task<WrittenModel> SaveAsync(string path, LoadedModel model, CancellationToken cancellationToken)
    {
        var document = model.Document;
        var result = new WrittenModel(path, document.Id, document.DisplayName, document.Kind,
            ModelObjects.Count(document), model.Diagnostics);
        await models.SaveNewAsync(path, model, cancellationToken);
        return result;
    }
}
