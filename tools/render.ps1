# Offline prototype, run from any directory with pwsh.
param([switch]$Stills)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not $Stills) { Get-Command ffmpeg.exe -ErrorAction Stop | Out-Null }
    New-Item -ItemType Directory -Force -Path '.\tools\work' | Out-Null
    & $compiler /nologo /codepage:65001 /optimize+ /platform:x64 /r:System.Drawing.dll /out:tools\work\Preview.exe tools\LayerBake.cs tools\Orbit.cs tools\Sheet.cs tools\Sprite.cs tools\Preview.cs
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    if ($Stills) { & .\tools\work\Preview.exe --stills }
    else { & .\tools\work\Preview.exe }
    if ($LASTEXITCODE -ne 0) { throw "Renderer exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}
