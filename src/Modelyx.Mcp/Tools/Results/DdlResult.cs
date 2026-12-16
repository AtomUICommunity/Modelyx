using Modeling.Application.Diagnostics;
using Modeling.Domain.Shared;

namespace Modelyx.Mcp.Tools.Results;

/// <summary>指定目标方言的建库 SQL 与生成诊断。</summary>
/// <param name="TargetDialect">SQL 采用的数据库方言。</param>
/// <param name="TargetDialectVersion">方言所对应的数据库版本。</param>
/// <param name="Sql">生成的文本。现有生成器阻止完整输出时为空。</param>
/// <param name="Diagnostics">模型读取及生成阶段的诊断。</param>
internal sealed record DdlResult(DatabaseDialectKind TargetDialect, string TargetDialectVersion, string Sql,
    IReadOnlyList<ModelDiagnostic> Diagnostics);
