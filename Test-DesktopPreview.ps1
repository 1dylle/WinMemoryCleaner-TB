# Use in an isolated Windows CI profile. WPF settings can be saved by the view model.
param(
    [string] $Executable = "$PSScriptRoot/build/single/WinMemoryCleaner.exe",
    [string] $Output = "$PSScriptRoot/build/preview"
)
$ErrorActionPreference = 'Stop'
$folder = Join-Path ([IO.Path]::GetTempPath()) ('wmc-ui-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder -Force | Out-Null
New-Item -ItemType Directory -Path $Output -Force | Out-Null
$Output = (Resolve-Path $Output).Path
try {
    $app = Join-Path $folder 'WinMemoryCleaner.exe'
    Copy-Item -LiteralPath $Executable -Destination $app
    # Use a private font on runners without the Windows Chinese language pack.
    if (!(Test-Path "$env:WINDIR/Fonts/msyh.ttc")) {
        $fontPath = Join-Path $folder 'NotoSansSC-Regular.otf'
        $url = 'https://raw.githubusercontent.com/notofonts/noto-cjk/main/Sans/SubsetOTF/SC/NotoSansSC-Regular.otf'
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $fontPath -TimeoutSec 30
            if ((Get-FileHash $fontPath).Hash -ne 'faa6c9df652116dde789d351359f3d7e5d2285a2b2a1f04a2d7244df706d5ea9') {
                throw 'Unexpected font digest'
            }
        } catch {
            Remove-Item $fontPath -ErrorAction SilentlyContinue
            Write-Warning 'CJK font unavailable; using English preview.'
        }
    }

    $source = Join-Path $folder 'Preview.cs'
    @'
using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WinMemoryCleaner;

class Preview
{
    static FontFamily fallback;
    static readonly string Base = AppDomain.CurrentDomain.BaseDirectory;

    static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    static void Save(MainWindow window, string name)
    {
        window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
        var root = (FrameworkElement)window.Content;
        if (fallback != null)
        {
            foreach (var text in Descendants(root).OfType<TextBlock>().ToList())
                if (text.Text.Any(c => c >= 0x3400 && c <= 0x9fff))
                    text.SetCurrentValue(TextBlock.FontFamilyProperty, fallback);
        }
        window.UpdateLayout();
        if (name == "home" && !Descendants(root).OfType<UsageDial>().Any(d => d.IsVisible && d.Percentage == 47 && d.ActualWidth > 50))
            throw new InvalidOperationException("Physical usage dial binding or layout failed");
        if (name == "home-virtual" && !Descendants(root).OfType<ProgressBar>().Any(p => p.IsVisible && p.Value > 0))
            throw new InvalidOperationException("Virtual memory binding or layout failed");
        int width = (int)Math.Ceiling(root.ActualWidth);
        int height = (int)Math.Ceiling(root.ActualHeight);
        if (width < 150 || height < 80 || width > 4096 || height > 4096)
            throw new InvalidOperationException("Unexpected window size: " + width + " x " + height);
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using (var stream = File.Create(Path.Combine(Base, name + ".png")))
            encoder.Save(stream);
        Console.WriteLine("{0}: {1} x {2}", name, width, height);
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
            // Suppress the queued startup callback before pumping the dispatcher.
            // This keeps the tray, native worker and logon registration out of the preview.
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
            if (File.Exists(Path.Combine(Base, "NotoSansSC-Regular.otf")))
                fallback = new FontFamily(new Uri(Base), "./#Noto Sans SC");
            bool chinese = fallback != null || Fonts.SystemFontFamilies.Any(f => f.Source == "Microsoft YaHei");
            Settings.FontSize = 14;
            Settings.CompactMode = Settings.ShowVirtualMemory = false;
            Localizer.Language = new Language(CultureInfo.GetCultureInfo(chinese ? "zh-Hans" : "en"));
            ThemeManager.Theme = Enums.Theme.Dark;
            Console.WriteLine("Preview language: " + Localizer.Language.Name);
            PresentationTraceSources.Refresh();
            var bindings = PresentationTraceSources.DataBindingSource;
            bindings.Switch.Level = SourceLevels.Error;
            bindings.Listeners.Add(new ConsoleTraceListener());

            var vm = ((ViewModelLocator)app.Resources["ViewModelLocator"]).MainViewModel;
            const long GiB = 1024L * 1024 * 1024;
            vm.Computer.Memory = new Memory(new Structs.Windows.MemoryStatusEx {
                TotalPhys = 32 * GiB, AvailPhys = 17 * GiB, MemoryLoad = 47,
                TotalPageFile = 48 * GiB, AvailPageFile = 28 * GiB
            });

            var window = new MainWindow { ShowInTaskbar = false, ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = -8000 };
            window.Show();
            if (window.DataContext != vm) throw new InvalidOperationException("Missing view model");
            if (((ContentControl)window.FindName("SettingsHost")).Content != null)
                throw new InvalidOperationException("Settings should not load on startup");
            if (vm.KeyboardKeys.Count() != 38)
                throw new InvalidOperationException("Expected A-Z and F1-F12");
            Save(window, "home");
            var compact = (Button)window.FindName("CompactButton");
            compact.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Save(window, "compact");
            compact.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settings.ShowVirtualMemory = true;
            vm.RaisePropertyChanged("ShowVirtualMemory");
            Save(window, "home-virtual");
            var settings = (Button)window.FindName("SettingsButton");
            settings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Save(window, "settings");
            var host = (ContentControl)window.FindName("SettingsHost");
            var panel = (FrameworkElement)host.Content;
            if (!panel.IsVisible || panel.ActualWidth < 100)
                throw new InvalidOperationException("Settings panel not visible");
            foreach (var name in new[] { "CleaningTab", "TrayTab" })
            {
                var tab = (RadioButton)panel.FindName(name);
                tab.IsChecked = true;
                Save(window, name);
            }
            ((Button)window.FindName("BackButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            if (host.IsVisible || !settings.IsVisible)
                throw new InvalidOperationException("Settings navigation did not return home");
            vm.Dispose();
            vm.ReinitializeAfterHibernation();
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
    $runner = Join-Path $folder 'Preview.exe'
    $referenceDir = "${env:ProgramFiles(x86)}/Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8"
    $references = @($app, "$referenceDir/PresentationFramework.dll", "$referenceDir/PresentationCore.dll", "$referenceDir/WindowsBase.dll", "$referenceDir/System.Xaml.dll")
    $options = $references | ForEach-Object { "/reference:$_" }
    & "$fx/csc.exe" /nologo /platform:x64 "/out:$runner" @options $source
    if ($LASTEXITCODE) { throw "Preview compilation failed ($LASTEXITCODE)" }
    $launch = New-Object System.Diagnostics.ProcessStartInfo
    $launch.FileName = $runner
    $launch.WorkingDirectory = $folder
    $launch.UseShellExecute = $false
    $process = [Diagnostics.Process]::Start($launch)
    if (!$process.WaitForExit(45000)) {
        $process.Kill()
        throw 'Preview timed out'
    }
    Get-ChildItem -LiteralPath $folder -Filter '*.png' | Copy-Item -Destination $Output -Force
    if ($process.ExitCode) { throw "Preview rendering failed ($($process.ExitCode))" }
} finally {
    Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
}
