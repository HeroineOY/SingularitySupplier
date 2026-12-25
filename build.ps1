param([switch]$SkipArt)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $managed = (Resolve-Path -LiteralPath '..\..\OxygenNotIncluded_Data\Managed').Path
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = Join-Path $PSScriptRoot 'SingularitySupplier'
    $tmp = Join-Path $PSScriptRoot 'tools\work'
    New-Item -ItemType Directory -Path $tmp -Force | Out-Null
    $opts = @('/nologo','/codepage:65001','/utf8output','/optimize+','/warn:4')
    $refs = @('mscorlib','netstandard','System','System.Core','0Harmony','Assembly-CSharp','Assembly-CSharp-firstpass',
        'UnityEngine','UnityEngine.CoreModule','UnityEngine.ImageConversionModule','UnityEngine.UI','UnityEngine.UIModule',
        'UnityEngine.TextRenderingModule','UnityEngine.AnimationModule','Unity.TextMeshPro','UnityEngine.Physics2DModule')
    $optsLib = @('/target:library','/nostdlib+','/noconfig',"/out:$tmp\SingularitySupplier.dll")
    foreach($name in $refs) {
        $dll=Join-Path $managed "$name.dll"
        if(-not (Test-Path -LiteralPath $dll)) { throw "Missing game reference $dll" }
        $optsLib+="/reference:$dll"
    }
    $sources=(Get-ChildItem -LiteralPath .\src -Filter '*.cs' -File).FullName
    & $csc @opts @optsLib @sources
    if ($LASTEXITCODE) { throw 'Mod compilation failed' }
    if (-not $SkipArt) {
        & $csc @opts /platform:x64 /r:System.Drawing.dll /out:tools\work\Bake.exe tools\LayerBake.cs tools\Orbit.cs tools\Sprite.cs tools\Bake.cs src\Balance.cs
        if ($LASTEXITCODE) {throw 'Asset tool compilation failed'}
        & .\tools\work\Bake.exe
        if ($LASTEXITCODE) {throw 'Asset export failed'}
    }
    $anim='anim\assets\singularity_dock\singularity_dock'
    $required = @('mod.yaml','mod_info.yaml','preview.png',"$($anim)_anim.bytes","$($anim)_build.bytes","$anim.png",
        'art\lens.png','art\horizon.png','art\disk.png','art\neutron.png','art\width.txt','translations\en.txt','translations\zh.txt')
    foreach($asset in $required) {
        $item=Get-Item -LiteralPath (Join-Path $out $asset)
        if ($item.Length -eq 0) {throw "Empty asset $asset"}
    }
    Copy-Item -LiteralPath "$tmp\SingularitySupplier.dll" -Destination $out -Force
    Write-Host "OK: $out\SingularitySupplier.dll"
} finally {
    Pop-Location
}
