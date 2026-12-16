using System.Net;

namespace Modeling.Workbench.Services.Collaboration;

/// <summary>团队服务返回可供工作台呈现的错误信息。</summary>
/// <param name="statusCode">用于处理会话过期或版本冲突的状态码。</param>
/// <param name="message">团队服务提供的反馈。</param>
internal sealed class TeamApiException(HttpStatusCode statusCode, string message) : Exception(message)
{
    /// <summary>失败的团队 API 状态码。</summary>
    public HttpStatusCode StatusCode { get; } = statusCode;
}
