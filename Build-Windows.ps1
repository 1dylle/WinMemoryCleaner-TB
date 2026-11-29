# Run from an x64 Developer PowerShell for Visual Studio 2026.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$taskbar = Join-Path $root 'taskbar'
$memory = Join-Path $root 'memory/src'
$nativeOutput = Join-Path $root 'build/native'
$appOutput = Join-Path $root 'build/WinMemoryCleaner'
$nugetSource = 'https://api.nuget.org/v3/index.json'

function Invoke-BuildTool {
    param([string] $Tool, [string[]] $Arguments)

    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Tool failed with exit code $LASTEXITCODE."
    }
}

Invoke-BuildTool 'dotnet' @(
    'build', (Join-Path $memory 'build.csproj'), '-c', 'Release',
    '-p:PlatformTarget=x64', '-o', $appOutput
)

Push-Location $taskbar
try {
    Invoke-BuildTool 'nuget' @('restore', 'TranslucentTB.slnx', '-NonInteractive', '-Source', $nugetSource)
    Invoke-BuildTool 'msbuild' @(
        'TranslucentTB/TranslucentTB.vcxproj', '/m:1', "/p:SolutionDir=$taskbar/",
        '/p:Configuration=Release', '/p:Platform=x64', '/p:BuildType=Dev',
        '/p:SkipSigning=true', '/p:MemoryCleanerBridge=true', '/p:EnableSourceLink=false',
        "/p:OutDir=$nativeOutput/"
    )
}
finally {
    Pop-Location
}

foreach ($file in @('MemoryCleaner.Taskbar.dll', 'ExplorerTAP.dll', 'ExplorerHooks.dll', 'ProgramLog.dll')) {
    Copy-Item -LiteralPath (Join-Path $nativeOutput $file) -Destination $appOutput
}

Copy-Item -LiteralPath (Join-Path $taskbar 'LICENSE.md') -Destination (Join-Path $appOutput 'LICENSE-TranslucentTB.md')
Copy-Item -LiteralPath (Join-Path $root 'memory/LICENSE') -Destination (Join-Path $appOutput 'LICENSE-WinMemoryCleaner.txt')
Copy-Item -LiteralPath (Join-Path $root 'memory/NUnit-LICENSE.txt') -Destination $appOutput
Write-Host "Windows x64 output is in $appOutput"
