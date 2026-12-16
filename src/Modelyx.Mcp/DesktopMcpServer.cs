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
    private CancellationTokenSource? _lifetime;
    private NamedPipeServerStream? _pipe;

    private static NamedPipeServerStream Listen() => new(PipeName, PipeDirection.InOut, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);

    /// <summary>先取得管道所有权，再向设置页报告成功。</summary>
    public void Start(ModelWorkspaceViewModel workspace, string root, bool edit, bool team, Action<string> status)
    {
        if (!Path.IsPathFullyQualified(root) || !Directory.Exists(root) ||
            File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("请选择本机普通模型目录。");
        var pipe = Listen();
        _pipe = pipe;
        _lifetime = new CancellationTokenSource();
        var ct = _lifetime.Token;
        var runtime = new WorkbenchRuntime(workspace, edit, team, ct);
        void Report(string message) => Dispatcher.UIThread.Post(() => status(message));
        _ = Task.Run(async () =>
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    await pipe.WaitForConnectionAsync(ct);
                    Report("已连接 · 本机 AI 客户端");
                    await McpHost.Build(root, runtime, pipe).RunAsync(ct);
                    pipe.Dispose();
                    ct.ThrowIfCancellationRequested();
                    pipe = Listen();
                    _pipe = pipe;
                    Report("已启用 · 等待 AI 连接");
                }
            }
            catch (Exception) when (ct.IsCancellationRequested) { }
            catch (Exception) { Report("连接中断，请停止后重新启用。"); }
            finally { pipe.Dispose(); }
        });
    }

    /// <summary>立即撤销本次授权，不影响其他工作台。</summary>
    public void Stop()
    {
        _lifetime?.Cancel();
        _pipe?.Dispose();
        _lifetime?.Dispose();
        _pipe = null;
        _lifetime = null;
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
            Console.Error.WriteLine("无法连接 Modelyx。请在同一账号的桌面工作台打开 AI → MCP 服务并启用，确认未被其他客户端占用。");
            return 2;
        }
    }
}
