using System.Diagnostics;
using System.Runtime.Versioning;

namespace Modeling.Workbench.ViewModels;

/// <summary>让系统自带的 Windows PowerShell 等待工作台释放文件，包路径和摘要只作为数据传递。</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsUpdate
{
    internal static void Start(string path, string digest)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory
        };
        start.Environment["MODELYX_PACKAGE"] = path;
        start.Environment["MODELYX_HASH"] = digest;
        start.Environment["MODELYX_PARENT"] = Environment.ProcessId.ToString();
        start.Environment["MODELYX_EXE"] = Environment.ProcessPath;
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add(Install);
        using var worker = Process.Start(start) ?? throw new InvalidOperationException("无法启动 Windows PowerShell。");
    }

    // 保持只读锁直到安装完成，避免校验通过后文件被换掉。禁止强制关闭其他工作台或重启系统。
    private const string Install = """
        $ErrorActionPreference = 'Stop'
        $package = $env:MODELYX_PACKAGE
        $exe = $env:MODELYX_EXE
        try {
            $parent = Get-Process -Id $env:MODELYX_PARENT -ErrorAction SilentlyContinue
            if ($parent -and !$parent.WaitForExit(60000)) { throw 'Modelyx is still running.' }
            $file = [IO.File]::Open($package,'Open','Read','Read')
            try {
                if ((Get-FileHash -InputStream $file -Algorithm SHA256).Hash -ne $env:MODELYX_HASH) { throw 'SHA-256 mismatch.' }
                if ([IO.Path]::GetExtension($package) -eq '.msi') {
                    $installer = Join-Path ([Environment]::SystemDirectory) 'msiexec.exe'
                    $arguments = '/i "' + $package + '" /passive /norestart MSIRESTARTMANAGERCONTROL=Disable REBOOT=ReallySuppress'
                    $proc = Start-Process -FilePath $installer -ArgumentList $arguments -Wait -PassThru
                    if ($proc.ExitCode -notin 0,3010) { throw "Windows Installer: $($proc.ExitCode)" }
                } else {
                    Add-Type -AssemblyName System.IO.Compression.FileSystem
                    $folder = Join-Path ([IO.Path]::GetDirectoryName($package)) ([IO.Path]::GetFileNameWithoutExtension($package))
                    if (Test-Path -LiteralPath $folder) { throw 'Destination already exists.' }
                    [IO.Compression.ZipFile]::ExtractToDirectory($package,$folder)
                    $exe = Join-Path $folder 'Modelyx.exe'
                }
            } finally { $file.Dispose() }
            Start-Process -FilePath $exe -WorkingDirectory ([IO.Path]::GetDirectoryName($exe))
        } catch {
            Add-Type -AssemblyName System.Windows.Forms
            [Windows.Forms.MessageBox]::Show(($_.Exception.Message + [Environment]::NewLine + $package),'Modelyx update failed')
        }
        """;
}
