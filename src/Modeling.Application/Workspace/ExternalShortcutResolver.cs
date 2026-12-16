using Modeling.Domain.BusinessProcess;
using Modeling.Domain.Conceptual;
using Modeling.Domain.Documents;
using Modeling.Domain.Logical;
using Modeling.Domain.ObjectOriented;
using Modeling.Domain.Physical;

namespace Modeling.Application.Workspace;

/// <summary>
/// 跨模型外部快捷方式（External Shortcut）解析器，在工作空间已打开文档集合中按目标标识或源文件 ObjectID 定位真实对象。
/// </summary>
public sealed class ExternalShortcutResolver
{
    /// <summary>
    /// 初始化外部快捷方式解析器实例。
    /// </summary>
    public ExternalShortcutResolver()
    {
    }

    /// <summary>
    /// 根据快捷方式目标标识（支持工作台稳定 Id、源文件 ObjectID GUID 或对象代码）在已打开的工作空间文档中查找目标对象。
    /// </summary>
    /// <param name="targetIdOrCode">快捷方式保存的目标标识或代码。</param>
    /// <param name="openDocuments">当前工作空间中已打开的模型文档及可选文件路径。</param>
    /// <param name="excludeDocumentId">可选排除的源文档标识（优先跨文档解析）。</param>
    /// <returns>若命中真实目标则返回定位信息，否则返回 <c>null</c>。</returns>
    public ExternalShortcutTarget? Resolve(
        string? targetIdOrCode,
        IEnumerable<(ModelDocument Document, string? FilePath)> openDocuments,
        string? excludeDocumentId = null)
    {
        if (string.IsNullOrWhiteSpace(targetIdOrCode))
        {
            return null;
        }

        string needle = targetIdOrCode.Trim().Trim('{', '}');
        List<(ModelDocument Document, string? FilePath)> candidates = openDocuments.ToList();

        // 优先匹配跨文档目标，再兜底同文档内目标
        foreach ((ModelDocument doc, string? path) in candidates
            .OrderBy(c => string.Equals(c.Document.Id, excludeDocumentId, StringComparison.OrdinalIgnoreCase) ? 1 : 0))
        {
            ExternalShortcutTarget? match = SearchInDocument(doc, path, needle);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    /// <summary>
    /// 在单个模型文档的所有核心对象集合中检索指定标识。
    /// </summary>
    /// <param name="doc">目标文档。</param>
    /// <param name="filePath">文档路径。</param>
    /// <param name="needle">标准化后的目标标识。</param>
    /// <returns>匹配到的外部快捷方式目标，未命中返回 <c>null</c>。</returns>
    private static ExternalShortcutTarget? SearchInDocument(ModelDocument doc, string? filePath, string needle)
    {
        foreach (Table table in doc.Tables)
        {
            if (Matches(needle, table.Id, table.SourceObjectId, table.Code))
            {
                return new ExternalShortcutTarget(doc.Id, doc.DisplayName, table.Id, table.DisplayName, "Table", filePath);
            }
        }

        foreach (ConceptualEntity entity in doc.ConceptualEntities)
        {
            if (Matches(needle, entity.Id, entity.SourceObjectId, entity.Code))
            {
                return new ExternalShortcutTarget(doc.Id, doc.DisplayName, entity.Id, entity.DisplayName, "ConceptualEntity", filePath);
            }
        }

        foreach (LogicalEntity entity in doc.LogicalEntities)
        {
            if (Matches(needle, entity.Id, entity.SourceObjectId, entity.Code))
            {
                return new ExternalShortcutTarget(doc.Id, doc.DisplayName, entity.Id, entity.DisplayName, "LogicalEntity", filePath);
            }
        }

        foreach (BpmNode node in doc.BpmNodes)
        {
            if (node.Kind != BpmNodeKind.ProcessShortcut && Matches(needle, node.Id, null, node.Code))
            {
                return new ExternalShortcutTarget(doc.Id, doc.DisplayName, node.Id, node.Name, "BpmNode", filePath);
            }
        }

        foreach (OomClassifier cls in doc.OomClassifiers)
        {
            if (Matches(needle, cls.Id, cls.SourceObjectId, cls.Name))
            {
                return new ExternalShortcutTarget(doc.Id, doc.DisplayName, cls.Id, cls.DisplayName, "OomClassifier", filePath);
            }
        }

        return null;
    }

    /// <summary>
    /// 判断查询标识是否与对象的内部标识、源文件 GUID 或代码匹配。
    /// </summary>
    /// <param name="needle">查询标识。</param>
    /// <param name="id">内部稳定标识。</param>
    /// <param name="sourceObjectId">可选源文件 ObjectID。</param>
    /// <param name="code">可选对象代码。</param>
    /// <returns>匹配返回 <c>true</c>。</returns>
    private static bool Matches(string needle, string id, string? sourceObjectId, string? code)
    {
        return string.Equals(id.Trim('{', '}'), needle, StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrWhiteSpace(sourceObjectId)
                && string.Equals(sourceObjectId.Trim('{', '}'), needle, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(code)
                && string.Equals(code, needle, StringComparison.OrdinalIgnoreCase));
    }
}
