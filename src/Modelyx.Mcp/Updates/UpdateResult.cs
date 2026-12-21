using Modeling.Updates;

namespace Modelyx.Mcp.Updates;

/// <summary>只读检查结果。必须先确认 Error 为空，再判断是否存在适配的稳定更新。</summary>
/// <param name="CurrentVersion">运行中 MCP 版本。</param>
/// <param name="LatestVersion">最新稳定版本，暂无时为空。</param>
/// <param name="Available">是否存在更高版本。</param>
/// <param name="ReleaseUrl">对应发行页面或全部发行列表。</param>
/// <param name="Package">新版的可验证资产，没有适用包时为空。</param>
/// <param name="Subscribed">是否已启用推送监听。</param>
/// <param name="InvalidServer">推送地址是否配置错误。</param>
/// <param name="Error">网络或解析失败提示。</param>
/// <param name="BundledWithDesktop">为真时通过桌面程序更新，包和推送状态均对应桌面版。</param>
internal sealed record UpdateResult(string CurrentVersion, string? LatestVersion, bool Available,
    Uri ReleaseUrl, ReleasePackage? Package, bool Subscribed, bool InvalidServer, string? Error, bool BundledWithDesktop);
