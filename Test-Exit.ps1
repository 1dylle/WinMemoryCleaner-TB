# For disposable Windows CI accounts only. Exercise the actual standalone EXE.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe = (Resolve-Path 'build/single/WinMemoryCleaner.exe').Path
$key = 'HKCU:\SOFTWARE\WinMemoryCleaner\Settings\TaskbarMerge'
New-Item $key -Force | Out-Null
New-ItemProperty $key CloseToTheNotificationArea -PropertyType DWord -Value 1 -Force | Out-Null
New-ItemProperty $key StartMinimized -PropertyType DWord -Value 0 -Force | Out-Null
foreach ($round in 1,2) {
    $p = Start-Process -FilePath $exe -PassThru
    try {
        $button = $null
        $condition = New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty,'ExitButton')
        for ($i = 0; $i -lt 100 -and !$button; $i++) {
            Start-Sleep -Milliseconds 150
            $p.Refresh()
            if ($p.HasExited) { throw 'Premature exit' }
            if ($p.MainWindowHandle -eq 0) { continue }
            $window = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
            $button = $window.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
        }
        if (!$button) { throw 'Missing close button' }
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        if (!$p.WaitForExit(8000) -or $p.ExitCode -ne 0) { throw 'Close did not exit cleanly' }
        Write-Host "Exit verified in $($watch.ElapsedMilliseconds) ms"
        Move-Item $exe "$exe.test"
        Move-Item "$exe.test" $exe
    } finally {
        if (!$p.HasExited) { $p.Kill() }
        $p.Dispose()
    }
}
