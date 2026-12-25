param(
    [string]$Message,
    [switch]$SkipArt,
    [switch]$SkipBuild,
    [switch]$NoPush,
    [string]$Tag,
    [switch]$Release,
    [switch]$DeployLocal,
    [switch]$DryRun,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

function Invoke-Git {
    param([string[]]$GitArgs)
    & git @GitArgs
    if ($LASTEXITCODE -ne 0) {
        throw "git $($GitArgs -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Find-GhCli {
    $cmd = Get-Command gh -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $localApp = $env:LOCALAPPDATA
    if ($localApp) {
        $candidate = Get-ChildItem -Path (Join-Path $localApp 'Programs') -Filter 'gh.exe' -Recurse -Depth 3 -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending | Select-Object -First 1
        if ($candidate) { return $candidate.FullName }
    }
    return $null
}

Push-Location -LiteralPath $repoRoot
try {
    if (-not (Test-Path -LiteralPath '.git')) {
        throw "Not a Git repository: $repoRoot"
    }

    if ($Release -and [string]::IsNullOrWhiteSpace($Tag)) {
        throw "-Release requires -Tag (for example: -Tag v1.4.2)"
    }

    # Ensure repo-managed Git hooks are active.
    $hooksPath = (& git config --get core.hooksPath 2>$null)
    if ($hooksPath -ne '.githooks') {
        Invoke-Git @('config', 'core.hooksPath', '.githooks')
        Write-Host "Enabled repository Git hooks (.githooks)."
    }

    # Read mod_info.yaml version for tag consistency check.
    $infoPath = Join-Path $repoRoot 'SingularitySupplier\mod_info.yaml'
    $versionLine = Get-Content -LiteralPath $infoPath | Where-Object { $_ -match '^\s*version\s*:\s*(.+?)\s*$' } | Select-Object -First 1
    if (-not $versionLine) { throw "Cannot parse version from $infoPath" }
    $modVersion = ($versionLine -replace '^\s*version\s*:\s*', '').Trim().Trim('"', "'")

    if ($Tag) {
        if ($Tag -notmatch '^v\d+\.\d+\.\d+([-.][0-9A-Za-z.]+)?$') {
            throw "Invalid tag '$Tag'. Expected SemVer format like v1.4.2"
        }
        if ($Tag -ne "v$modVersion") {
            throw "Tag '$Tag' does not match SingularitySupplier/mod_info.yaml version '$modVersion' (expected 'v$modVersion')."
        }
    }

    # Check working tree changes.
    $dirty = @(& git status --porcelain)
    if ($dirty.Count -gt 0 -and -not $DryRun) {
        if ([string]::IsNullOrWhiteSpace($Message)) {
            throw "Working tree has uncommitted changes; provide -Message (Conventional Commits format, e.g. 'fix(lens): ...')."
        }
        $ccPattern = '^(feat|fix|docs|style|refactor|perf|test|build|ci|chore|revert|art)(\([a-z0-9._/-]+\))?!?: .{3,}$'
        if ($Message -notmatch $ccPattern) {
            throw "Commit message must follow Conventional Commits (<type>(<scope>): <summary>). Received: $Message"
        }
    } elseif ($dirty.Count -eq 0 -and -not $Tag -and -not $Release -and -not $DeployLocal -and -not $DryRun) {
        Write-Host "Working tree clean. Nothing to commit or push."
        return
    }

    # Guard against skipping build when code or art sources changed.
    $changedPaths = @($dirty | ForEach-Object {
        if ($_.Length -gt 3) { $_.Substring(3).Trim().Trim('"') }
    })
    $codeOrArtChanged = $changedPaths | Where-Object {
        $_ -match '^(src/|source/|tools/.*\.cs$|build\.ps1$|SingularitySupplier/translations/)'
    }
    if ($SkipBuild -and $codeOrArtChanged -and -not $Force) {
        throw "Code/art source files changed ($($codeOrArtChanged -join ', ')). Remove -SkipBuild (use -SkipArt for C#-only edits), or pass -Force."
    }

    # Step 1: Build & verify gate.
    if (-not $SkipBuild) {
        $useSkipArt = [bool]$SkipArt
        $bakedProbe = Join-Path $repoRoot 'SingularitySupplier\art\lens.png'
        if ($useSkipArt -and -not (Test-Path -LiteralPath $bakedProbe)) {
            Write-Host "Baked art assets missing locally; running full art bake instead of -SkipArt."
            $useSkipArt = $false
        }
        Write-Host "==> Running build.ps1$(if ($useSkipArt) { ' -SkipArt' })"
        if ($useSkipArt) {
            & pwsh -NoProfile -File (Join-Path $repoRoot 'build.ps1') -SkipArt
        } else {
            & pwsh -NoProfile -File (Join-Path $repoRoot 'build.ps1')
        }
        if ($LASTEXITCODE -ne 0) { throw "build.ps1 failed; aborting commit/push." }

        Write-Host "==> Running tools/verify.ps1"
        & pwsh -NoProfile -File (Join-Path $repoRoot 'tools\verify.ps1')
        if ($LASTEXITCODE -ne 0) { throw "tools/verify.ps1 failed; aborting commit/push." }
    } else {
        Write-Host "==> Skipping build/verify (-SkipBuild)."
    }

    # Re-evaluate git status after build/verify (generated files are gitignored).
    $dirtyAfter = @(& git status --porcelain)
    $branch = (& git branch --show-current).Trim()
    if ([string]::IsNullOrWhiteSpace($branch)) {
        throw "Detached HEAD state; checkout a branch before shipping."
    }

    if ($DryRun) {
        Write-Host "==> [DryRun] Verification passed. Current Git changes:"
        if ($dirtyAfter.Count -eq 0) {
            Write-Host "  (working tree clean)"
        } else {
            & git status --short
        }
        Write-Host "  Branch: $branch"
        if ($Message) { Write-Host "  Message: $Message" }
        if ($Tag) { Write-Host "  Tag: $Tag" }
        return
    }

    # Step 2: Stage & commit verified changes.
    $commitSha = $null
    if ($dirtyAfter.Count -gt 0) {
        Write-Host "==> Staging verified changes"
        Invoke-Git @('add', '-A')
        & git diff --cached --stat
        Write-Host "==> Committing"
        Invoke-Git @('commit', '-m', $Message)
        $commitSha = (& git rev-parse --short HEAD).Trim()
        Write-Host "OK: Committed $commitSha on $branch"
    } else {
        $commitSha = (& git rev-parse --short HEAD).Trim()
        Write-Host "Working tree clean; HEAD is $commitSha"
    }

    # Step 3: Optional annotated tag.
    if ($Tag) {
        $existingTag = (& git tag -l $Tag)
        if (-not $existingTag) {
            Write-Host "==> Creating annotated tag $Tag"
            Invoke-Git @('tag', '-a', $Tag, '-m', "Release $Tag")
        } else {
            Write-Host "Tag $Tag already exists locally; reusing it."
        }
    }

    # Step 4: Push branch (and tag) to remote.
    if (-not $NoPush) {
        $remotes = @(& git remote)
        if ($remotes -contains 'origin') {
            Write-Host "==> Pushing $branch to origin"
            Invoke-Git @('push', '-u', 'origin', $branch)
            if ($Tag) {
                Write-Host "==> Pushing tag $Tag to origin"
                Invoke-Git @('push', 'origin', $Tag)
            }
        } else {
            Write-Warning "Remote 'origin' is not configured; skipped push."
        }
    } else {
        Write-Host "==> Skipped push (-NoPush)."
    }

    # Step 5: Optional package + GitHub Release.
    if ($Release) {
        if ($NoPush) {
            throw "Cannot publish GitHub Release with -NoPush."
        }
        $gh = Find-GhCli
        if (-not $gh) {
            throw "GitHub CLI (gh) not found. Install gh or upload zip manually."
        }
        Write-Host "==> Packaging release archive"
        $zipPath = & pwsh -NoProfile -File (Join-Path $repoRoot 'tools\package.ps1') | Select-Object -Last 1
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $zipPath)) {
            throw "tools/package.ps1 failed."
        }

        Write-Host "==> Publishing GitHub Release $Tag"
        & $gh release view $Tag *> $null
        if ($LASTEXITCODE -eq 0) {
            & $gh release upload $Tag $zipPath --clobber
        } else {
            & $gh release create $Tag $zipPath --title "Singularity Supplier $Tag" --generate-notes
        }
        if ($LASTEXITCODE -ne 0) { throw "gh release failed." }
    }

    # Step 6: Optional local ONI Mod deployment.
    if ($DeployLocal) {
        $localMod = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Klei\OxygenNotIncluded\mods\Local\SingularitySupplier'
        Write-Host "==> Deploying to $localMod"
        New-Item -ItemType Directory -Path $localMod -Force | Out-Null
        $srcMod = Join-Path $repoRoot 'SingularitySupplier'
        Copy-Item -Path (Join-Path $srcMod '*') -Destination $localMod -Recurse -Force
        Write-Host "OK: Deployed to $localMod"
    }

    Write-Host ""
    Write-Host "DONE: $branch @ $commitSha"
    Write-Host "Rollback command if needed: git revert $commitSha"
} finally {
    Pop-Location
}
