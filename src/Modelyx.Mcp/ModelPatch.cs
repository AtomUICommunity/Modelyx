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

    /// <summary>在最新副本上应用补丁。若提供并发前的快照，则逐步核对相同操作在两份副本上的目标。</summary>
    public static void Apply(JsonNode root, JsonArray changes, JsonNode? original = null)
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
            if (original is not null)
            {
                if (!Unchanged(original, root, path, op))
                    throw new McpException($"并发编辑冲突：{path} 已变化，整批未应用。请重新调用 workbench_model。");
                // 同批操作可以引用前一步刚插入的对象，需要同步推进基准副本。
                ApplyOne(original, path, op, change?["value"]?.DeepClone());
            }
            ApplyOne(root, path, op, change?["value"]?.DeepClone());
        }
    }

    /// <summary>只比较写入位置和沿途对象的身份。数组下标移位时即使目标字段值相同，也不能改到另一个对象。</summary>
    private static bool Unchanged(JsonNode? before, JsonNode? now, string path, string op)
    {
        var parts = path[1..].Split('/');
        for (int position = 0; position < parts.Length; position++)
        {
            string key = Decode(parts[position]);
            if (before is JsonObject a && now is JsonObject b)
            {
                if (!JsonNode.DeepEquals(a["id"], b["id"]) ||
                    !a.TryGetPropertyValue(key, out before) || !b.TryGetPropertyValue(key, out now)) return false;
            }
            else if (before is JsonArray left && now is JsonArray right)
            {
                // 尾部追加不依赖下标。按位置插入则必须保证整个目标数组未变。
                if (position == parts.Length - 1 && op == "add")
                    return key == "-" || JsonNode.DeepEquals(left, right);
                if (!int.TryParse(key, out int i) || i < 0 || i >= left.Count || i >= right.Count) return false;
                before = left[i];
                now = right[i];
                if (before is not JsonObject item || item["id"] is null)
                    return JsonNode.DeepEquals(left, right);
            }
            else return false;
        }
        return JsonNode.DeepEquals(before, now);
    }

    /// <summary>执行已校验的单项操作。每个副本独占其 JSON 值，测试失败时中止本批提交。</summary>
    private static void ApplyOne(JsonNode root, string path, string op, JsonNode? value)
    {
        if (op == "test")
        {
            if (!JsonNode.DeepEquals(Read(root, path), value)) throw new McpException("模型值与预期不符，已放弃修改。");
            return;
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
