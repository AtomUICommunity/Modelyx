using System.Text.Json.Nodes;
using ModelContextProtocol;

namespace Modelyx.Mcp;

/// <summary>支持 JSON Pointer 和有界的 add、remove、replace、test。只在副本操作，失败整批丢弃。</summary>
internal static class ModelPatch
{
    private static string Decode(string segment) => segment.Replace("~1", "/").Replace("~0", "~");

    public static JsonNode? Read(JsonNode root, string pointer)
    {
        if (pointer == "") return root;
        if (!pointer.StartsWith('/')) throw new McpException("模型路径需以 / 开头。");
        JsonNode? node = root;
        foreach (string part in pointer[1..].Split('/').Select(Decode))
            node = node switch
            {
                JsonObject obj when obj.TryGetPropertyValue(part, out var child) => child,
                JsonArray array when int.TryParse(part, out int i) && i >= 0 && i < array.Count => array[i],
                _ => throw new McpException("未找到模型路径，请先通过 workbench_model 核对。")
            };
        return node;
    }

    public static void Apply(JsonNode root, JsonArray changes)
    {
        if (changes.Count is < 1 or > 500) throw new McpException("一次需提交 1 至 500 个操作。");
        foreach (var change in changes)
        {
            string path = change?["path"]?.GetValue<string>() ?? "";
            string op = change?["op"]?.GetValue<string>() ?? "";
            if (!path.StartsWith('/') || path.Split('/')[1] is "schemaVersion" or "id" or "kind" or "nativeModelXml"
                or "currentUserRole" or "activeBranch" or "revisions" or "checkedOutBy" or "generatedFromDocumentId" or "generatedFromKind")
                throw new McpException("不能修改根文档、身份、角色、版本或原生载荷。");
            if (op is not ("test" or "replace" or "add" or "remove") ||
                op != "remove" && change?.AsObject().ContainsKey("value") != true)
                throw new McpException("操作必须为 test、add、remove 或 replace，写入和比较需提供 value。");
            var value = change?["value"]?.DeepClone();
            if (op == "test")
            {
                if (!JsonNode.DeepEquals(Read(root, path), value)) throw new McpException("模型值与预期不符，已放弃修改。");
                continue;
            }
            int slash = path.LastIndexOf('/');
            string key = Decode(path[(slash + 1)..]);
            var parent = Read(root, path[..slash]);
            if (parent is JsonArray list)
            {
                int index = key == "-" && op == "add" ? list.Count : int.Parse(key);
                if (op == "add") list.Insert(index, value);
                else if (op == "remove") list.RemoveAt(index);
                else list[index] = value;
            }
            else if (parent is JsonObject obj && obj.ContainsKey(key))
            {
                if (op == "remove") obj.Remove(key);
                else obj[key] = value;
            }
            else throw new McpException("无法写入未知属性。请核对模型 JSON 的属性名称和大小写。");
        }
    }
}
