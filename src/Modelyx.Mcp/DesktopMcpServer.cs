using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Threading;
using Microsoft.Extensions.Hosting;
using Modeling.Workbench.Services;
using Modeling.Workbench.ViewModels;

namespace Modelyx.Mcp;

/// <summary>仅绑定同一系统用户的本机管道。一个窗口独占服务名，停用时取消监听和正在使用的连接。</summary>
public sealed class DesktopMcpServer : IDesktopMcpServer
{
    private static readonly string PipeName = "modelyx-" + Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))))[..20];
    private readonly string _pipeName;
    private readonly object _sync = new();
    private CancellationTokenSource? _lifetime;
    private NamedPipeServerStream? _listener;
    private readonly HashSet<NamedPipeServerStream> _clients = [];

    /// <summary>桌面入口与 stdio 桥接进程使用同一用户专属名称。</summary>
    public DesktopMcpServer() : this(PipeName) { }

    /// <summary>允许集成测试使用独立管道，避免连接或占用实际工作台。</summary>
    internal DesktopMcpServer(string pipeName) => _pipeName = pipeName;

    /// <summary>首个实例取得当前用户的服务名，后续实例在该窗口持有端点期间接收其他客户端。</summary>
    private NamedPipeServerStream Listen(bool first) => new(_pipeName, PipeDirection.InOut,
        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None));

    /// <inheritdoc/>
    public void Start(ModelWorkspaceViewModel workspace, bool edit, bool team, Action<int?> connections)
    {
        lock (_sync)
        {
            if (_lifetime is not null) throw new InvalidOperationException("MCP 服务已启用。");
            var first = _listener = Listen(true);
            var lifetime = _lifetime = new CancellationTokenSource();
            var ct = lifetime.Token;
            // 所有会话共享权限、版本和 UI 调度锁，协议状态和请求编号由各自的宿主管理。
            var runtime = new WorkbenchRuntime(workspace, edit, team, ct);
            _ = Task.Run(() => AcceptAsync(first, runtime, connections, ct));
        }
    }

    /// <summary>连接建立后先补齐监听实例，再独立运行客户端，避免慢客户端阻塞后续握手。</summary>
    private async Task AcceptAsync(NamedPipeServerStream listener, WorkbenchRuntime runtime,
        Action<int?> connections, CancellationToken ct)
    {
        try
        {
            while (true)
            {
                await listener.WaitForConnectionAsync(ct);
                lock (_sync)
                {
                    if (ct.IsCancellationRequested) return;
                    var client = listener;
                    listener = _listener = Listen(false);
                    _clients.Add(client);
                    int count = _clients.Count;
                    Dispatcher.UIThread.Post(() => connections(count));
                    _ = Task.Run(() => ServeAsync(client, runtime, connections, ct));
                }
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (Exception)
        {
            // 仅监听端点失效才通知面板停止整轮服务，旧代次的通知由面板过滤。
            Dispatcher.UIThread.Post(() => connections(null));
        }
    }

    /// <summary>每个管道拥有独立的 MCP 宿主。断流、协议异常和取消只清理对应会话。</summary>
    private async Task ServeAsync(NamedPipeServerStream client, WorkbenchRuntime runtime,
        Action<int?> connections, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            await McpHost.Build(null, runtime, client).RunAsync(ct);
        }
        catch (Exception ex) when (ct.IsCancellationRequested || ex is IOException or ObjectDisposedException) { }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError("MCP 会话结束：{0}", ex.Message); }
        finally
        {
            lock (_sync)
            {
                client.Dispose();
                if (_clients.Remove(client))
                {
                    int count = _clients.Count;
                    Dispatcher.UIThread.Post(() => connections(count));
                }
            }
        }
    }

    /// <summary>同步释放监听端和所有已接入管道，保证停用后可立即重新启动。</summary>
    public void Stop()
    {
        lock (_sync)
        {
            if (_lifetime is null) return;
            _lifetime.Cancel();
            _listener?.Dispose();
            _listener = null;
            foreach (var client in _clients) client.Dispose();
            _clients.Clear();
            _lifetime.Dispose();
            _lifetime = null;
        }
    }

    /// <summary>客户端作为 stdio 子进程启动时仅转发 MCP 消息，不能自行拉起或授权桌面服务。</summary>
    public static async Task<int> BridgeAsync()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(4000);
            using var stop = new CancellationTokenSource();
            var input = Console.OpenStandardInput().CopyToAsync(pipe, stop.Token);
            var output = pipe.CopyToAsync(Console.OpenStandardOutput(), stop.Token);
            await await Task.WhenAny(input, output);
            stop.Cancel();
            return 0;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("无法连接 Modelyx。请在同一账号的桌面工作台打开 AI → MCP 服务并启用。");
            return 2;
        }
    }
}
