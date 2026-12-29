# Windows PowerShell 5.1. This measures icon generation only, excluding the shell and screen compositor.
param([string] $ExePath = 'build/single/WinMemoryCleaner.exe')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $ExePath).Path)
$tray = $assembly.GetType('WinMemoryCleaner.NotificationService', $true)
$cacheType = $assembly.GetType('WinMemoryCleaner.NotificationService+NumberIconCache', $true)
$draw = $tray.GetMethod('DrawNumber', [Reflection.BindingFlags]'NonPublic,Static')
$get = $cacheType.GetMethod('Get', [Reflection.BindingFlags]'NonPublic,Instance')
$cache = [Activator]::CreateInstance($cacheType, $true)
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;

public static class TrayPerf
{
    public static void Run(MethodInfo draw, MethodInfo get, object cache)
    {
        const int iterations = 2000;
        var direct = (Func<int, Color, Icon>)Delegate.CreateDelegate(typeof(Func<int, Color, Icon>), draw);
        var cached = (Func<int, Color, Icon>)Delegate.CreateDelegate(typeof(Func<int, Color, Icon>), cache, get);
        var colors = new[] { Color.Black, Color.White };
        // Warm both paths using a different percentage.
        foreach (var color in colors)
        {
            using (direct(35, color)) { }
            cached(35, color);
        }

        var timer = Stopwatch.StartNew();
        for (int i = 0; i < iterations; i++)
        {
            using (direct(47, colors[i % 2])) { }
        }
        timer.Stop();
        var before = timer.Elapsed.TotalMilliseconds;

        var last = new Icon[2];
        int generated = 0;
        timer.Restart();
        for (int i = 0; i < iterations; i++)
        {
            int slot = i % 2;
            var icon = cached(47, colors[slot]);
            if (!ReferenceEquals(last[slot], icon))
                generated++;
            last[slot] = icon;
        }
        timer.Stop();
        Console.WriteLine("Alternating black/white at 47% (icon generation only): {0} uncached in {1:F3} ms, {2} generated with cache in {3:F3} ms",
            iterations, before, generated, timer.Elapsed.TotalMilliseconds);
        if (generated != 2 || ReferenceEquals(last[0], last[1]))
            throw new Exception("Repeated color switches did not reuse two distinct frames.");

        if (ReferenceEquals(cached(48, Color.White), last[1]))
            throw new Exception("Percentage change did not invalidate the frame.");
        if (ReferenceEquals(cached(48, Color.White), cached(48, Color.Green)))
            throw new Exception("Color change did not invalidate the frame.");
    }
}
'@
try {
    [TrayPerf]::Run($draw, $get, $cache)
} finally {
    $cache.Dispose()
}

# Display units must not affect percentages used for alerts and automatic cleanup.
$statsType = $assembly.GetType('WinMemoryCleaner.MemoryStats', $true)
$stats = [Activator]::CreateInstance($statsType, [object[]]@([long](16GB - 512MB), [long]16GB, $null))
if ($stats.Used.Percentage -ne 3 -or $stats.Free.Percentage -ne 97) {
    throw 'Expected 3% of 16 GiB for 512 MiB used.'
}
