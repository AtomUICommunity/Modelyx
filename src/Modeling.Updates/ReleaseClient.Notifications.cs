using System.Net.ServerSentEvents;

namespace Modeling.Updates;

public sealed partial class ReleaseClient
{
    private volatile Version? _seen;

    /// <summary>记录用户已看到的最高版本。设置目录不可写时仍在当前进程去重。</summary>
    public void MarkSeen(Version version)
    {
        if (version <= _seen) return;
        _seen = version;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_marker)!);
            var temp = _marker + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, version.ToString());
                File.Move(temp, _marker, true);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>长期监听版本提示，断网自动退避重连，退出随宿主取消。仅在 GitHub 已发布对应稳定版后回调。</summary>
    public async Task WatchAsync(Func<ReleaseInfo, Task> notify, CancellationToken token)
    {
        if (_channel == ReleaseChannel.Desktop && !InvalidServer &&
            Environment.GetEnvironmentVariable("MODELYX_UPDATE_SERVER") != "off")
        {
            try
            {
                var latest = await CheckAsync(token).ConfigureAwait(false);
                if (latest != null && IsNewer(latest.Version)) await notify(latest).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or HttpRequestException
                or InvalidDataException or System.Text.Json.JsonException or InvalidOperationException
                or KeyNotFoundException or FormatException)
            {
                // 启动检查失败时仍可手动重试或等待推送。
            }
        }
        if (_events is null) return;
        try
        {
            if (File.Exists(_marker) && Version.TryParse(File.ReadAllText(_marker), out var saved)) _seen = saved;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        int delay = 2;
        var nextCheck = DateTimeOffset.MinValue;
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
                idle.CancelAfter(TimeSpan.FromSeconds(60));
                using var response = await Http.GetAsync(_events, HttpCompletionOption.ResponseHeadersRead, idle.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentType?.MediaType != "text/event-stream") throw new InvalidDataException();
                using var stream = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
                await foreach (var item in SseParser.Create(stream).EnumerateAsync(idle.Token).ConfigureAwait(false))
                {
                    idle.CancelAfter(TimeSpan.FromSeconds(60));
                    delay = 2;
                    if (ParseTag(_channel, item.Data) is not { } version || !IsNewer(version)
                        || version <= _seen || DateTimeOffset.UtcNow < nextCheck) continue;
                    // 网关重复发送最新标签作为心跳。即使推送先于发行可见，也可稍后自行恢复。
                    nextCheck = DateTimeOffset.UtcNow.AddMinutes(2);
                    var release = await CheckAsync(token).ConfigureAwait(false);
                    if (release is null || release.Version < version || release.Version <= _seen) continue;
                    await notify(release).ConfigureAwait(false);
                    MarkSeen(release.Version);
                    nextCheck = DateTimeOffset.MinValue;
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or HttpRequestException
                or InvalidDataException or System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException
                or FormatException)
            {
                // 后台网络故障不打扰编辑或协议会话，手动检查仍显示明确原因。
            }
            try { await Task.Delay(TimeSpan.FromSeconds(delay + Random.Shared.NextDouble()), token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            delay = Math.Min(120, delay * 2);
        }
    }
}
