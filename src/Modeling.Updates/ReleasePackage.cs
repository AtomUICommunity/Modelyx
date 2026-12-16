namespace Modeling.Updates;

/// <summary>GitHub 资产清单中与当前发行匹配的完整下载信息。</summary>
/// <param name="Name">本机平台及架构对应的固定文件名。</param>
/// <param name="Url">指定仓库的 HTTPS 下载地址。</param>
/// <param name="Size">声明的字节数，下载时逐块限制。</param>
/// <param name="Sha256">64 位十六进制 SHA-256 摘要。</param>
public sealed record ReleasePackage(string Name, Uri Url, long Size, string Sha256);
