using System.Security.Cryptography;

namespace Modeling.Updates;

public sealed partial class ReleaseClient
{
    /// <summary>仅接受 GitHub 发行资产的 HTTPS 分发站，逐跳检查，禁止降级及附带凭据。</summary>
    internal static bool IsAssetHost(Uri url) => url.Scheme == "https" && url.IsDefaultPort && url.UserInfo == ""
        && url.Host is "release-assets.githubusercontent.com" or "objects.githubusercontent.com"
            or "github-releases.githubusercontent.com";

    /// <summary>把选定的发行包流式下载到个人目录，核对长度和 SHA-256 后才改为正式文件名。不会启动或覆盖程序。</summary>
    public async Task<string> DownloadAsync(ReleaseInfo release, IProgress<int> progress, CancellationToken token)
    {
        if (release.Package is not { } package || !IsNewer(release.Version)) throw new InvalidDataException();
        var tag = (_channel == ReleaseChannel.Desktop ? "v" : "mcp-v") + release.Version;
        var name = AssetName(release.Version);
        if (package.Name != name || package.Url != new Uri(_web, $"{Repository}/releases/download/{tag}/{name}"))
            throw new InvalidDataException();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        var url = package.Url;
        for (int hop = 0; hop <= 3; hop++)
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                if (response.Headers.Location is not { IsAbsoluteUri: true } next || !IsAssetHost(next))
                    throw new InvalidDataException();
                url = next;
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long size && size != package.Size) throw new InvalidDataException();
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            return await SaveVerifiedAsync(package, stream, progress, timeout.Token).ConfigureAwait(false);
        }
        throw new InvalidDataException();
    }

    /// <summary>各次下载独立暂存，取消、截断、超长及摘要错误均删除临时文件。已存在的同名文件保留。</summary>
    internal async Task<string> SaveVerifiedAsync(ReleasePackage package, Stream stream, IProgress<int> progress, CancellationToken token)
    {
        var directory = Path.Combine(Path.GetDirectoryName(_marker)!, "downloads");
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $"{Guid.NewGuid():N}.part");
        var target = Path.Combine(directory, package.Name);
        try
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                byte[] buffer = new byte[65536];
                long total = 0;
                int percent = -1;
                int count;
                while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
                {
                    total += count;
                    if (total > package.Size) throw new InvalidDataException();
                    sha.AppendData(buffer, 0, count);
                    await file.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    int next = (int)(100 * total / package.Size);
                    if (next != percent) progress.Report(percent = next);
                }
                if (total != package.Size || !Convert.ToHexString(sha.GetHashAndReset()).Equals(package.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
            }
            token.ThrowIfCancellationRequested();
            if (File.Exists(target)) target = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(package.Name)}-{Guid.NewGuid():N}{Path.GetExtension(package.Name)}");
            File.Move(temp, target);
            return target;
        }
        finally { File.Delete(temp); }
    }
}
