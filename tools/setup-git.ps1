$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

Push-Location -LiteralPath $repoRoot
try {
    if (-not (Test-Path -LiteralPath '.git')) {
        throw "Not a Git repository: $repoRoot"
    }

    git config core.hooksPath .githooks
    git config core.quotepath false
    git config pull.rebase false
    git config push.autoSetupRemote true

    $name = git config user.name
    $email = git config user.email
    if ([string]::IsNullOrWhiteSpace($name) -or [string]::IsNullOrWhiteSpace($email)) {
        Write-Warning "Git user.name or user.email is not configured. Run: git config user.name / user.email"
    }

    $branch = git branch --show-current
    $hooksPath = git config --get core.hooksPath
    Write-Host "OK: Git configured for SingularitySupplier"
    Write-Host "  Repo:      $repoRoot"
    Write-Host "  Branch:    $branch"
    Write-Host "  HooksPath: $hooksPath"
    Write-Host "  Author:    $name <$email>"
} finally {
    Pop-Location
}
