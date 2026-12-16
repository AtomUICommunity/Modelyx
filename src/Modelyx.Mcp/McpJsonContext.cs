using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using Modeling.Application.Analysis;
using Modeling.Application.CodeGen;
using Modeling.Application.Diff;
using Modeling.Application.Reporting;
using Modeling.Domain.Shared;
using Modeling.Workbench.Canvas;
using Modelyx.Mcp.Models;
using Modelyx.Mcp.Tools.Results;
using Modelyx.Mcp.Updates;

namespace Modelyx.Mcp;

/// <summary>在编译期登记 McpJsonContext 的 JSON 类型，避免 Native AOT 运行时反射。</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(JsonNode))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(JsonArray))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(Guid))]
[JsonSerializable(typeof(DateTime))]
[JsonSerializable(typeof(DateTimeOffset))]
[JsonSerializable(typeof(TimeSpan))]
[JsonSerializable(typeof(byte))]
[JsonSerializable(typeof(sbyte))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(ushort))]
[JsonSerializable(typeof(uint))]
[JsonSerializable(typeof(ulong))]
[JsonSerializable(typeof(char))]
[JsonSerializable(typeof(double[]))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(IReadOnlyList<string>))]
[JsonSerializable(typeof(DiffMatchStrategy))]
[JsonSerializable(typeof(ModelConversion))]
[JsonSerializable(typeof(ReportFormat))]
[JsonSerializable(typeof(TargetCodeLanguage))]
[JsonSerializable(typeof(DatabaseDialectKind))]
[JsonSerializable(typeof(UpdateResult))]
[JsonSerializable(typeof(ModelSummary))]
[JsonSerializable(typeof(ModelObjectDetails))]
[JsonSerializable(typeof(ModelValidation))]
[JsonSerializable(typeof(ModelComparison))]
[JsonSerializable(typeof(PageResult<ImpactAnalysisItem>))]
[JsonSerializable(typeof(PageResult<ModelFileEntry>))]
[JsonSerializable(typeof(PageResult<ModelObjectMatch>))]
[JsonSerializable(typeof(DdlResult))]
[JsonSerializable(typeof(MigrationPreview))]
[JsonSerializable(typeof(WrittenModel))]
[JsonSerializable(typeof(CanvasBendPointRequest))]
[JsonSerializable(typeof(CanvasConnectRequest))]
[JsonSerializable(typeof(CanvasMultiMoveRequest))]
[JsonSerializable(typeof(CanvasPlaceRequest))]
[JsonSerializable(typeof(CanvasResizeRequest))]
internal sealed partial class McpJsonContext : JsonSerializerContext;
