using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Modeling.Domain.Documents;
using Modeling.Persistence.Serialization;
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
    /// <param name="before">客户端读取的版本，已包含本批之前的操作。</param>
    /// <param name="now">最新版本，已同步执行本批之前的操作。</param>
    /// <param name="path">已通过根字段限制的 JSON Pointer。</param>
    /// <param name="op">待执行的补丁操作。</param>
    /// <returns>两份快照的操作目标一致，或可以无冲突地新增成员时为真。</returns>
    private static bool Unchanged(JsonNode? before, JsonNode? now, string path, string op)
    {
        var parts = path[1..].Split('/');
        for (int position = 0; position < parts.Length; position++)
        {
            string key = Decode(parts[position]);
            if (before is JsonObject a && now is JsonObject b)
            {
                if (!JsonNode.DeepEquals(a["id"], b["id"])) return false;
                bool existed = a.TryGetPropertyValue(key, out before);
                bool exists = b.TryGetPropertyValue(key, out now);
                // 两端原本都省略的可选属性可以新增。另一方已经写入或删除该属性时不能覆盖。
                if (!existed || !exists)
                    return position == parts.Length - 1 && op == "add" && !existed && !exists;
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

    /// <summary>沿模型的源生成 JSON 契约检查被省略的属性，避免把拼错的字段写入后又在反序列化时丢弃。</summary>
    /// <param name="parentPath">已由 <see cref="Read"/> 验证对象存在且数组下标有效的父路径。</param>
    /// <param name="key">已解码的末级 JSON 属性名，大小写须与模型输出一致。</param>
    /// <returns>父对象声明了可读写的模型属性时为真，不接受任意字典键或只读计算属性。</returns>
    private static bool CanAddProperty(string parentPath, string key)
    {
        var options = ModelJsonContext.Default.Options;
        var contract = options.GetTypeInfo(typeof(ModelDocument));
        foreach (string part in parentPath.Split('/').Skip(1).Select(Decode))
        {
            Type? child = contract.Kind switch
            {
                JsonTypeInfoKind.Object => contract.Properties.FirstOrDefault(p => p.Name == part && p.Get is not null)?.PropertyType,
                JsonTypeInfoKind.Enumerable => contract.ElementType,
                _ => null
            };
            if (child is null) return false;
            contract = options.GetTypeInfo(child);
        }
        return contract.Kind == JsonTypeInfoKind.Object &&
            contract.Properties.Any(p => p.Name == key && p.Get is not null && p.Set is not null);
    }

    /// <summary>执行已校验的单项操作。每个副本独占其 JSON 值，测试失败时中止本批提交。</summary>
    /// <param name="root">本批操作独占的模型副本。</param>
    /// <param name="path">目标属性或数组位置的 JSON Pointer。</param>
    /// <param name="op">已校验的操作名称。</param>
    /// <param name="value">写入或比较的值，删除时忽略。</param>
    /// <exception cref="McpException">路径、属性名无效或测试值不匹配。</exception>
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
        else if (parent is JsonObject obj && (obj.ContainsKey(key) || op == "add" && CanAddProperty(path[..slash], key)))
        {
            if (op == "remove") obj.Remove(key);
            else obj[key] = value;
        }
        else throw new McpException("无法写入未知属性。请核对模型 JSON 的属性名称和大小写。");
    }
}
