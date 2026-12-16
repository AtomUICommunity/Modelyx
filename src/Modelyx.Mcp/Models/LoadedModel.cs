using Modeling.Application.Diagnostics;
using Modeling.Domain.Documents;

namespace Modelyx.Mcp.Models;

/// <summary>本次请求加载的模型文档及其格式兼容信息。</summary>
/// <param name="Document">经过导入或迁移的统一模型。</param>
/// <param name="Diagnostics">文件打开和引用核验阶段报告的问题。</param>
/// <param name="IsFutureVersion">是否仅按已知字段读取了未来架构。</param>
internal sealed record LoadedModel(ModelDocument Document, IReadOnlyList<ModelDiagnostic> Diagnostics, bool IsFutureVersion);
