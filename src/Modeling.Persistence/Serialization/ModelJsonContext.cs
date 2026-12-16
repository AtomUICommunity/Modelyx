using System.Text.Json;
using System.Text.Json.Serialization;
using Modeling.Domain.Documents;

namespace Modeling.Persistence.Serialization;

/// <summary>在编译期登记 ModelJsonContext 的 JSON 类型，避免 Native AOT 运行时反射。</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, UseStringEnumConverter = true, RespectNullableAnnotations = true, WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(ModelDocument))]
public sealed partial class ModelJsonContext : JsonSerializerContext;
