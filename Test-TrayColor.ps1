# Run against the build output in an isolated Windows CI user profile.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path 'build/WinMemoryCleaner/WinMemoryCleaner.exe').Path)
$settings = $assembly.GetType('WinMemoryCleaner.Settings', $true)
$tray = $assembly.GetType('WinMemoryCleaner.NotificationService', $true)
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$resolve = $tray.GetMethod('GetTextColor', $flags)
$draw = $tray.GetMethod('DrawNumber', $flags)
$settings::TrayIconWarningLevel = 61
$settings::TrayIconDangerLevel = 87
$settings::TrayIconWarningColor = [Drawing.Color]::Orange
$settings::TrayIconDangerColor = [Drawing.Color]::Crimson
foreach ($theme in [uint32]1,[uint32]2) {
    $ordinary = if ($theme -eq 1) { 'Black' } else { 'White' }
    $green = if ($theme -eq 1) { 'DarkGreen' } else { 'LightGreen' }
    foreach ($sample in 60,61,86,87,100,86,60) {
        foreach ($clean in $false,$true) {
            $expected = if ($clean) { $green } elseif ($sample -ge 87) { 'Crimson' } elseif ($sample -ge 61) { 'Orange' } else { $ordinary }
            $color = $resolve.Invoke($null, @($sample,$theme,$clean))
            if ($color.Name -ne $expected) { throw "Sample $sample theme $theme cleaning $clean yielded $color" }
            $icon = $draw.Invoke($null,@($sample,$color))
            $bitmap = $icon.ToBitmap()
            try {
                if ($bitmap.GetPixel(0,0).A -ne 0) { throw 'Opaque tray background' }
                $found = $false
                for ($x=0; $x -lt $bitmap.Width; $x++) {
                    for ($y=0; $y -lt $bitmap.Height; $y++) {
                        if ($bitmap.GetPixel($x,$y).ToArgb() -eq $color.ToArgb()) { $found = $true }
                    }
                }
                if (!$found) { throw "Missing digit pixels for $color" }
            } finally { $bitmap.Dispose(); $icon.Dispose() }
        }
    }
}
