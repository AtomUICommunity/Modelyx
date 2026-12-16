using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Modeling.Domain.Documents;
using ModelContextProtocol;

namespace Modelyx.Mcp.Models;

/// <summary>按统一模型的集合读取顶层对象及其稳定标识，供 MCP 检索与详情查询使用。</summary>
internal static class ModelObjects
{
    private static readonly JsonSerializerOptions ContractOptions = Modeling.Persistence.Serialization.ModelJsonContext.Default.Options;

    // 对象类别沿用模型 JSON 字段名，排除仓库历史和由字符串组成的架构名称列表。
    private static readonly JsonPropertyInfo[] Collections = ContractOptions.GetTypeInfo(typeof(ModelDocument)).Properties
        .Where(property => property.Get is not null && property.Name != "revisions"
            && property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(List<>)
            && ContractOptions.GetTypeInfo(property.PropertyType.GenericTypeArguments[0]).Properties
                .Any(field => field.Name == "id" && field.PropertyType == typeof(string)))
        .OrderBy(property => property.Name, StringComparer.Ordinal)
        .ToArray();

    /// <summary>统计模型各顶层对象集合，包含空集合以便工具调用方发现可用类别。</summary>
    /// <param name="document">已完成解析和默认值初始化的模型。</param>
    /// <returns>以模型 JSON 字段名为键的对象数量。</returns>
    public static Dictionary<string, int> Count(ModelDocument document) =>
        Collections.ToDictionary(property => property.Name, property => ((IList?)property.Get!(document))?.Count ?? 0);

    /// <summary>按顶层集合枚举对象，并提供稳定 ID、名称和代码用于检索。</summary>
    /// <param name="document">已加载的模型。</param>
    /// <param name="collection">模型 JSON 中的顶层对象集合名，省略时遍历全部集合。</param>
    /// <returns>集合名、对象 ID、显示名、业务代码和领域对象。</returns>
    public static IEnumerable<(string Collection, string Id, string? Name, string? Code, object Value)> Enumerate(
        ModelDocument document, string? collection = null)
    {
        JsonPropertyInfo[] selected = Collections;
        if (collection is not null)
        {
            var property = Collections.FirstOrDefault(candidate => candidate.Name.Equals(collection, StringComparison.OrdinalIgnoreCase))
                ?? throw new McpException("未知对象类别。请使用 inspect_model 查看可用集合。");
            selected = [property];
        }

        foreach (JsonPropertyInfo property in selected)
        {
            if (property.Get!(document) is not IList objects)
            {
                continue;
            }

            var fields = ContractOptions.GetTypeInfo(property.PropertyType.GenericTypeArguments[0]).Properties;
            var id = fields.First(field => field.Name == "id").Get!;
            var name = fields.FirstOrDefault(field => field.Name is "displayName" or "title" or "name")?.Get;
            var code = fields.FirstOrDefault(field => field.Name is "code" or "constraintName")?.Get;
            foreach (object item in objects)
            {
                if (id(item) is string objectId)
                {
                    yield return (property.Name, objectId, name?.Invoke(item) as string, code?.Invoke(item) as string, item);
                }
            }
        }
    }
}
