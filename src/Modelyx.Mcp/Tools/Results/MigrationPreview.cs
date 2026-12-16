using Modeling.Domain.Shared;

namespace Modelyx.Mcp.Tools.Results;

/// <summary>基线模型到目标模型的迁移脚本预览。</summary>
/// <param name="TargetDialect">基线和目标共用的数据库方言。</param>
/// <param name="Sql">迁移预览文本，可能包含需补全的 SQL 注释。</param>
/// <param name="PendingCount">还需人工确认的差异数量。</param>
internal sealed record MigrationPreview(DatabaseDialectKind TargetDialect, string Sql, int PendingCount);
