using System.Text.Json;
using System.Text.Json.Serialization;
using Modeling.Workbench.Services.AuditFields;

namespace Modeling.Workbench.ViewModels;

/// <summary>在编译期登记 PreferenceJsonContext 的 JSON 类型，避免 Native AOT 运行时反射。</summary>
[JsonSourceGenerationOptions(UseStringEnumConverter = true, WriteIndented = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(AppearancePreference))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(AuditFieldDefinition[]))]
internal sealed partial class PreferenceJsonContext : JsonSerializerContext;
