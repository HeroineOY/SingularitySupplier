param([switch]$Video,[switch]$Companion)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    New-Item -ItemType Directory -Path tools\work -Force | Out-Null
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $csc /nologo /codepage:65001 /optimize+ /out:tools\work\OrderChecks.exe tools\OrderChecks.cs tools\HoldChecks.cs tools\SourceChecks.cs src\Sources.cs src\Orders.cs src\HoldStock.cs src\VoidHold.cs src\DemandIndex.cs
    if ($LASTEXITCODE) { throw 'Order test compilation failed' }
    & .\tools\work\OrderChecks.exe
    if ($LASTEXITCODE) { throw 'Order regression failed' }
    & $csc /nologo /codepage:65001 /optimize+ /out:tools\work\MovementChecks.exe tools\MovementChecks.cs tools\JumpChecks.cs src\Jump.cs src\Movement.cs src\RouteField.cs src\Balance.cs
    if ($LASTEXITCODE) { throw 'Movement test compilation failed' }
    & .\tools\work\MovementChecks.exe
    if ($LASTEXITCODE) { throw 'Movement regression failed' }
    $sources = @('src\Balance.cs','src\RouteField.cs','tools\LayerBake.cs','tools\Orbit.cs','tools\Sprite.cs',
        'tools\Sheet.cs','tools\Preview.cs','tools\Verify.cs','tools\Companion.cs')
    & $csc /nologo /codepage:65001 /utf8output /optimize+ /platform:x64 /main:Verify /r:System.Drawing.dll /out:tools\work\Verify.exe @sources
    if ($LASTEXITCODE) { throw 'Compile failed' }
    $options = @()
    if ($Video) { $options+='--video' }
    if ($Companion) { $options+='--companion' }
    & .\tools\work\Verify.exe @options
    if ($LASTEXITCODE) { throw 'Verification failed' }
} finally {
    Pop-Location
}
