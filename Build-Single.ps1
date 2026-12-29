$ErrorActionPreference = 'Stop'
$bundle = Join-Path $PSScriptRoot 'build/bundle'
New-Item -ItemType Directory -Path $bundle -Force | Out-Null
$names = @('ProgramLog.dll','ExplorerHooks.dll','ExplorerTAP.dll','MemoryCleaner.Taskbar.dll')
$index = foreach ($name in $names) {
    $file = Join-Path $PSScriptRoot "build/WinMemoryCleaner/$name"
    $stream = [IO.File]::Create((Join-Path $bundle "$name.gz"))
    try {
        $gzip = [IO.Compression.GZipStream]::new($stream, [IO.Compression.CompressionMode]::Compress)
        try {
            $bytes = [IO.File]::ReadAllBytes($file)
            $gzip.Write($bytes, 0, $bytes.Length)
        } finally { $gzip.Dispose() }
    } finally { $stream.Dispose() }
    "$name $((Get-FileHash $file).Hash)"
}
$index | Set-Content (Join-Path $bundle 'index.txt') -Encoding ascii
dotnet build memory/src/build.csproj -c Release -p:PlatformTarget=x64 "-p:BundleDir=$bundle" -o build/single
if ($LASTEXITCODE) { throw 'Single EXE build failed' }
