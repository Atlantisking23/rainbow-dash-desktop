param(
    [string]$Tag = '',
    [switch]$NoOpen
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$commit = ''
$branch = 'main'
$subject = ''
$commitUtc = [DateTime]::UtcNow.ToString('o')

if (Test-Path -LiteralPath (Join-Path $root '.git')) {
    try {
        $prevErr = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $shaOut = & git -C $root rev-parse HEAD 2>$null
        if ($LASTEXITCODE -eq 0 -and $shaOut) { $commit = ($shaOut | Select-Object -First 1).Trim() }
        $brOut = & git -C $root rev-parse --abbrev-ref HEAD 2>$null
        if ($LASTEXITCODE -eq 0 -and $brOut) {
            $brText = ($brOut | Select-Object -First 1).Trim()
            if ($brText -and $brText -ne 'HEAD') { $branch = $brText }
        }
        $logOut = & git -C $root log -1 --format=%ct%x1f%s 2>$null
        if ($LASTEXITCODE -eq 0 -and $logOut) {
            $parts = ($logOut | Select-Object -First 1).Trim().Split([char]0x1f)
            if ($parts.Length -ge 2) {
                $unix = [long]$parts[0]
                $commitUtc = ([DateTime]'1970-01-01T00:00:00Z').AddSeconds($unix).ToString('o')
                $subject = $parts[1].Trim()
            }
        }
        $ErrorActionPreference = $prevErr
    } catch { }
}

$shortSha = if ($commit.Length -ge 7) { $commit.Substring(0, 7) } else { 'local' }
if ([string]::IsNullOrWhiteSpace($Tag)) {
    $Tag = 'v' + (Get-Date -Format 'yyyy.MM.dd') + '-' + $shortSha
}
$safeTag = [System.Text.RegularExpressions.Regex]::Replace($Tag.Trim(), '[^A-Za-z0-9._-]', '-')

$releaseDir = Join-Path $root 'release'
New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null
$zipName = "RainbowDash-$safeTag.zip"
$zipPath = Join-Path $releaseDir $zipName
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }

$stage = Join-Path ([System.IO.Path]::GetTempPath()) ('RainbowDashReleasePkg-' + [Guid]::NewGuid().ToString('N'))
$bundle = Join-Path $stage 'RainbowDash'
New-Item -ItemType Directory -Path $bundle -Force | Out-Null

$prevCommitEnv = $env:RAINBOW_BUILD_COMMIT
$prevBranchEnv = $env:RAINBOW_BUILD_BRANCH
$prevTagEnv = $env:RAINBOW_BUILD_RELEASE_TAG
try {
    $env:RAINBOW_BUILD_COMMIT = $commit
    $env:RAINBOW_BUILD_BRANCH = $branch
    $env:RAINBOW_BUILD_RELEASE_TAG = $safeTag
    & (Join-Path $root 'build.ps1') -OutPath (Join-Path $bundle 'RainbowDash.exe')
    if ($LASTEXITCODE -ne 0) { throw 'build.ps1 failed.' }

    foreach ($file in @('RainbowDash.exe.config', 'RainbowDash.manifest', 'README.md', 'CHANGELOG.md', 'CREDITS.md')) {
        $srcFile = Join-Path $root $file
        if (Test-Path -LiteralPath $srcFile) {
            Copy-Item -LiteralPath $srcFile -Destination (Join-Path $bundle $file) -Force
        }
    }

    $assetsSrc = Join-Path $root 'assets'
    $assetsDst = Join-Path $bundle 'assets'
    $assetsRoot = [System.IO.Path]::GetFullPath($assetsSrc).TrimEnd('\') + '\'
    Get-ChildItem -LiteralPath $assetsSrc -Recurse -File | ForEach-Object {
        if ($_.Name -ieq 'Thumbs.db' -or $_.Name -ieq 'Desktop.ini' -or $_.Extension -ieq '.tmp') { return }
        $rel = $_.FullName.Substring($assetsRoot.Length)
        # Skip raw reference/prompt source directories (44+ MB, never loaded at runtime) so the release ZIP stays comfortably under Gitee's 100 MB attachment limit.
        if ($rel -match '(^|\\)source\\') { return }
        $dst = Join-Path $assetsDst $rel
        $parent = Split-Path -Parent $dst
        if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
        Copy-Item -LiteralPath $_.FullName -Destination $dst -Force
    }

    $stateObj = @{
        commit = $commit
        branch = $branch
        releaseTag = $safeTag
        subject = $subject
        commitUtc = $commitUtc
        updatedUtc = [DateTime]::UtcNow.ToString('o')
    }
    $stateJson = $stateObj | ConvertTo-Json -Compress
    [System.IO.File]::WriteAllText((Join-Path $bundle '.rainbow-update.json'), $stateJson, (New-Object System.Text.UTF8Encoding($false)))

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
} finally {
    $env:RAINBOW_BUILD_COMMIT = $prevCommitEnv
    $env:RAINBOW_BUILD_BRANCH = $prevBranchEnv
    $env:RAINBOW_BUILD_RELEASE_TAG = $prevTagEnv
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }
}

$sizeMb = [Math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 2)
Write-Output ("Packaged: $zipPath ($sizeMb MB)")
Write-Output ("Release Tag: $safeTag | Commit: $shortSha")
Write-Output "Upload this .zip as an attachment to a Gitee Release (https://gitee.com/Atlantisking23/rainbow-dash-desktop/releases) for instant domestic China auto-updates!"
if (-not $NoOpen) {
    Start-Process 'explorer.exe' -ArgumentList ('/select,"' + $zipPath + '"')
}
