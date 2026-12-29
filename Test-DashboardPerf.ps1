# Isolated Windows CI runner. The measurement starts after application resources
# and sample data are ready. Each measurement launches a fresh STA process.
param(
    [string] $Baseline = "$PSScriptRoot/build/baseline/WinMemoryCleaner.exe",
    [string] $Current = "$PSScriptRoot/build/single/WinMemoryCleaner.exe"
)
$ErrorActionPreference = 'Stop'
$folder = Join-Path ([IO.Path]::GetTempPath()) ('wmc-perf-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
try {
    $source = Join-Path $folder 'DashboardPerf.cs'
    @'
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinMemoryCleaner;

class DashboardPerf
{
    static int CountVisuals(DependencyObject element)
    {
        int count = 1;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            count += CountVisuals(VisualTreeHelper.GetChild(element, i));
        return count;
    }

    static long HeapBytes()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return GC.GetTotalMemory(true);
    }

    [STAThread]
    static int Main()
    {
        try
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            DesignerProperties.IsInDesignModeProperty.OverrideMetadata(typeof(DependencyObject),
                new FrameworkPropertyMetadata(true));
            if (!App.IsInDesignMode) throw new InvalidOperationException("Design mode required");
            bool blocked = false;
            DispatcherHookEventHandler guard = delegate(object sender, DispatcherHookEventArgs e) {
                if (e.Operation.Priority == DispatcherPriority.Send)
                    blocked |= e.Operation.Abort();
            };
            dispatcher.Hooks.OperationPosted += guard;
            var app = new App();
            dispatcher.Hooks.OperationPosted -= guard;
            if (!blocked) throw new InvalidOperationException("Cannot isolate application startup");
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.InitializeComponent();
            Settings.FontSize = 14;
            Settings.CompactMode = Settings.ShowVirtualMemory = false;
            Localizer.Language = new Language(CultureInfo.GetCultureInfo("en"));
            ThemeManager.Theme = Enums.Theme.Dark;
            var vm = ((ViewModelLocator)app.Resources["ViewModelLocator"]).MainViewModel;
            const long GiB = 1024L * 1024 * 1024;
            vm.Computer.Memory = new Memory(new Structs.Windows.MemoryStatusEx {
                TotalPhys = 32 * GiB, AvailPhys = 17 * GiB, MemoryLoad = 47,
                TotalPageFile = 48 * GiB, AvailPageFile = 28 * GiB
            });
            dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
            var before = HeapBytes();
            var timer = Stopwatch.StartNew();
            var window = new MainWindow { ShowInTaskbar = false, ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = -8000 };
            window.Show();
            dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
            window.UpdateLayout();
            timer.Stop();
            var root = (FrameworkElement)window.Content;
            if (window.DataContext != vm || root.ActualWidth < 100 || root.ActualHeight < 70)
                throw new InvalidOperationException("Missing dashboard or sample data");
            int visuals = CountVisuals(root);
            var heap = HeapBytes();
            File.WriteAllText("sample.csv", String.Format(CultureInfo.InvariantCulture,
                "width,height,visuals,layoutMs,heapBytes,addedBytes\r\n{0},{1},{2},{3:F2},{4},{5}",
                root.ActualWidth, root.ActualHeight, visuals, timer.Elapsed.TotalMilliseconds, heap, heap - before));
            window.Close();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
'@ | Set-Content -Encoding UTF8 -LiteralPath $source
    $fx = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
    $refs = "${env:ProgramFiles(x86)}/Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8"
    $variants = @{ baseline = $Baseline; current = $Current }
    foreach ($variant in $variants.Keys) {
        $dir = Join-Path $folder $variant
        New-Item -ItemType Directory -Path $dir | Out-Null
        $app = Join-Path $dir 'WinMemoryCleaner.exe'
        Copy-Item -LiteralPath $variants[$variant] -Destination $app
        $references = @($app, "$refs/PresentationFramework.dll", "$refs/PresentationCore.dll", "$refs/WindowsBase.dll", "$refs/System.Xaml.dll")
        $options = $references | ForEach-Object { "/reference:$_" }
        & "$fx/csc.exe" /nologo /platform:x64 "/out:$dir/DashboardPerf.exe" @options $source
        if ($LASTEXITCODE) { throw "Benchmark build failed for $variant" }
    }
    $samples = @{ baseline = @(); current = @() }
    foreach ($round in 0..3) {
        $order = if ($round % 2) { 'current','baseline' } else { 'baseline','current' }
        foreach ($variant in $order) {
            $dir = Join-Path $folder $variant
            $launch = New-Object System.Diagnostics.ProcessStartInfo
            $launch.FileName = Join-Path $dir 'DashboardPerf.exe'
            $launch.WorkingDirectory = $dir
            $launch.UseShellExecute = $false
            $process = [Diagnostics.Process]::Start($launch)
            if (!$process.WaitForExit(20000)) {
                $process.Kill()
                throw "Dashboard benchmark timed out for $variant"
            }
            if ($process.ExitCode) { throw "Dashboard benchmark failed for $variant" }
            if ($round -gt 0) { $samples[$variant] += Import-Csv (Join-Path $dir 'sample.csv') }
        }
    }
    foreach ($variant in 'baseline','current') {
        $result = [ordered]@{ version = $variant }
        foreach ($key in 'width','height','visuals','layoutMs','heapBytes','addedBytes') {
            $values = $samples[$variant] | ForEach-Object { [double]::Parse($_.$key, [CultureInfo]::InvariantCulture) } | Sort-Object
            $result[$key] = $values[1]
        }
        Write-Output ('Dashboard median (3 samples) ' + ($result | ConvertTo-Json -Compress))
    }
} finally {
    Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
}
