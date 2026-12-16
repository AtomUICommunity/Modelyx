using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using Modeling.Persistence.Repository.Collaboration;

namespace Modeling.Workbench.Services.Collaboration;

/// <summary>在编译期登记 TeamJsonContext 的 JSON 类型，避免 Native AOT 运行时反射。</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(CloudProfile))]
[JsonSerializable(typeof(CloudTeamRequest))]
[JsonSerializable(typeof(TeamLogin))]
[JsonSerializable(typeof(SubscriptionCatalog))]
[JsonSerializable(typeof(TeamWorkspaceEntry[]))]
[JsonSerializable(typeof(TeamSession))]
[JsonSerializable(typeof(TeamRegistration))]
[JsonSerializable(typeof(TeamInvitation))]
[JsonSerializable(typeof(TeamMember[]))]
[JsonSerializable(typeof(TeamSubscriptionStatus))]
[JsonSerializable(typeof(SharedModelSummary[]))]
[JsonSerializable(typeof(SharedModelSummary))]
[JsonSerializable(typeof(SharedModelSnapshot))]
[JsonSerializable(typeof(SharedModelRevision[]))]
[JsonSerializable(typeof(SharedModelCommit))]
[JsonSerializable(typeof(ModelAccessChange))]
[JsonSerializable(typeof(RevisionRequest))]
[JsonSerializable(typeof(ReviewSnapshot))]
[JsonSerializable(typeof(ReviewDecision))]
internal sealed partial class TeamJsonContext : JsonSerializerContext;
