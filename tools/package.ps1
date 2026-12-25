param(
    [string]$OutputDir
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $repoRoot
try {
    $modDir = Join-Path $repoRoot 'SingularitySupplier'
    $infoPath = Join-Path $modDir 'mod_info.yaml'
    if (-not (Test-Path -LiteralPath $infoPath)) {
        throw "Missing $infoPath"
    }

    $versionLine = Get-Content -LiteralPath $infoPath | Where-Object { $_ -match '^\s*version\s*:\s*(.+?)\s*$' } | Select-Object -First 1
    if (-not $versionLine) {
        throw "Cannot parse version from $infoPath"
    }
    $version = ($versionLine -replace '^\s*version\s*:\s*', '').Trim().Trim('"', "'")

    $anim = 'anim/assets/singularity_dock/singularity_dock'
    $required = @(
        'SingularitySupplier.dll',
        'mod.yaml',
        'mod_info.yaml',
        'preview.png',
        "${anim}_anim.bytes",
        "${anim}_build.bytes",
        "$anim.png",
        'art/lens.png',
        'art/horizon.png',
        'art/disk.png',
        'art/neutron.png',
        'art/width.txt',
        'translations/en.txt',
        'translations/zh.txt'
    )

    foreach ($rel in $required) {
        $full = Join-Path $modDir ($rel -replace '/', '\')
        if (-not (Test-Path -LiteralPath $full)) {
            throw "Missing required packaged file: $rel (run build.ps1 first)"
        }
        $item = Get-Item -LiteralPath $full
        if ($item.Length -eq 0) {
            throw "Empty required packaged file: $rel"
        }
    }

    $destDir = if ($OutputDir) { $OutputDir } else { $repoRoot }
    New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    $zipPath = Join-Path $destDir "SingularitySupplier-$version.zip"
    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }

    $archive = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($rel in $required) {
            $src = Join-Path $modDir ($rel -replace '/', '\')
            $entryName = "SingularitySupplier/$rel"
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive,
                $src,
                $entryName,
                [System.IO.Compression.CompressionLevel]::Optimal
            ) | Out-Null
        }
    } finally {
        $archive.Dispose()
    }

    $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
    $sizeMB = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 2)
    Write-Host "OK: Packaged $zipPath ($($required.Count) files, $sizeMB MB)"
    Write-Host "    SHA-256: $hash"
    return $zipPath
} finally {
    Pop-Location
}
