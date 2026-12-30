# Isolated Windows runner only. Do not change the product or click the window close button.
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) ("tray-exit-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $copy = Join-Path $work 'WinMemoryCleaner.exe'
    Copy-Item build/single/WinMemoryCleaner.exe $copy
    $src = Join-Path $work 'TrayTest.cs'
    @'
using System;
using System.IO;
using System.Reflection;
using System.Windows.Threading;
using System.Windows.Forms;
using WinMemoryCleaner;
class TrayTest {
    [STAThread]
    static int Main() {
        var app = new App();
        app.InitializeComponent();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += delegate {
            timer.Stop();
            try {
                var field = typeof(App).GetField("_notifyIcon", BindingFlags.NonPublic | BindingFlags.Static);
                var icon = (NotifyIcon)field.GetValue(null);
                var items = icon.ContextMenuStrip.Items;
                var exit = items[items.Count - 1];
                if (!icon.Visible || !exit.Enabled || exit.Text != Localizer.String.Exit)
                    throw new InvalidOperationException("Expected enabled tray exit command");
                File.WriteAllText("clicked", "exit");
                exit.PerformClick();
            } catch (Exception ex) {
                Console.Error.WriteLine(ex);
                Environment.Exit(2);
            }
        };
        timer.Start();
        return app.Run();
    }
}
'@ | Set-Content -Encoding UTF8 $src
    $refs = "${env:ProgramFiles(x86)}/Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8"
    $argsForCompiler = @($copy,"$refs/PresentationFramework.dll","$refs/WindowsBase.dll","$refs/PresentationCore.dll","$refs/System.Xaml.dll","System.Windows.Forms.dll","System.Drawing.dll") | ForEach-Object { "/reference:$_" }
    $hostExe = Join-Path $work 'TrayTest.exe'
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /platform:x64 "/out:$hostExe" @argsForCompiler $src
    if ($LASTEXITCODE) { throw 'Test harness compilation failed' }
    $launch = New-Object System.Diagnostics.ProcessStartInfo
    $launch.FileName = $hostExe
    $launch.WorkingDirectory = $work
    $launch.UseShellExecute = $false
    $process = [Diagnostics.Process]::Start($launch)
    if (!$process.WaitForExit(20000)) {
        $process.Kill()
        throw 'Timed out waiting for the tray exit command'
    }
    if ($process.ExitCode -ne 0 -or !(Test-Path (Join-Path $work 'clicked'))) { throw 'Tray exit failed' }
    Remove-Item -LiteralPath $copy -ErrorAction Stop
    if (Test-Path $copy) { throw 'Application file still exists' }
    Write-Output 'Tray exit passed: test process exited and application copy was removed.'
    Get-Content "$env:TEMP/WinMemoryCleaner-Taskbar.log" -Tail 6 -ErrorAction SilentlyContinue
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
