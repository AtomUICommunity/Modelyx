using System.Text.Json;
using System.Text.Json.Serialization;
using Modeling.Application.Contracts;

namespace Modeling.Application.Serialization;

/// <summary>
/// 为目录网关与 WebAssembly 客户端提供相同的 JSON 契约和可裁剪的序列化元数据。
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(DatabaseCatalogSnapshot))]
public sealed partial class CatalogSnapshotJsonContext : JsonSerializerContext;
