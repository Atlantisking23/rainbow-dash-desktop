param([string]$OutPath = '')
$ErrorActionPreference = 'Stop'
$taskRoot = $PSScriptRoot
$taskOutExe = if ([string]::IsNullOrWhiteSpace($OutPath)) { Join-Path $taskRoot 'RainbowDash.exe' } else { $OutPath }
$taskFramework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $taskFramework 'csc.exe'))) {
    $taskFramework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$taskCompiler = Join-Path $taskFramework 'csc.exe'
if (-not (Test-Path -LiteralPath $taskCompiler)) { throw 'Windows .NET Framework compiler was not found.' }
$taskReferences = @(
    'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
    'System.Web.Extensions.dll', 'System.Xaml.dll', 'System.Xml.dll',
    'System.IO.Compression.FileSystem.dll',
    (Join-Path $taskFramework 'WPF\WindowsBase.dll'),
    (Join-Path $taskFramework 'WPF\PresentationCore.dll'),
    (Join-Path $taskFramework 'WPF\PresentationFramework.dll')
)
$buildCommit = $env:RAINBOW_BUILD_COMMIT
$buildBranch = $env:RAINBOW_BUILD_BRANCH
$buildReleaseTag = $env:RAINBOW_BUILD_RELEASE_TAG
if ([string]::IsNullOrWhiteSpace($buildBranch)) { $buildBranch = 'main' }
if ([string]::IsNullOrWhiteSpace($buildCommit)) {
    $gitEntry = Join-Path $taskRoot '.git'
    if (Test-Path -LiteralPath $gitEntry) {
        try {
            $prevErr = $ErrorActionPreference
            $ErrorActionPreference = 'Continue'
            $shaOut = & git -C $taskRoot rev-parse HEAD 2>$null
            if ($LASTEXITCODE -eq 0 -and $shaOut) { $buildCommit = ($shaOut | Select-Object -First 1).Trim() }
            $brOut = & git -C $taskRoot rev-parse --abbrev-ref HEAD 2>$null
            if ($LASTEXITCODE -eq 0 -and $brOut) {
                $brText = ($brOut | Select-Object -First 1).Trim()
                if ($brText -and $brText -ne 'HEAD') { $buildBranch = $brText }
            }
            $ErrorActionPreference = $prevErr
        } catch { }
    }
}
if ([string]::IsNullOrWhiteSpace($buildCommit) -or [string]::IsNullOrWhiteSpace($buildReleaseTag)) {
    $stateFile = Join-Path $taskRoot '.rainbow-update.json'
    if (Test-Path -LiteralPath $stateFile) {
        try {
            $stateObj = Get-Content -LiteralPath $stateFile -Raw -Encoding UTF8 | ConvertFrom-Json
            if ([string]::IsNullOrWhiteSpace($buildCommit) -and $stateObj -and $stateObj.commit) { $buildCommit = ([string]$stateObj.commit).Trim() }
            if ($stateObj -and $stateObj.branch) { $buildBranch = ([string]$stateObj.branch).Trim() }
            if ([string]::IsNullOrWhiteSpace($buildReleaseTag) -and $stateObj -and $stateObj.releaseTag) { $buildReleaseTag = ([string]$stateObj.releaseTag).Trim() }
        } catch { }
    }
}
if ($null -eq $buildCommit) { $buildCommit = '' }
if ($null -eq $buildReleaseTag) { $buildReleaseTag = '' }
$safeCommit = $buildCommit.Replace('\', '\\').Replace('"', '\"')
$safeBranch = $buildBranch.Replace('\', '\\').Replace('"', '\"')
$safeReleaseTag = $buildReleaseTag.Replace('\', '\\').Replace('"', '\"')
$builtUtc = [DateTime]::UtcNow.ToString('o')
$stampFile = Join-Path ([System.IO.Path]::GetTempPath()) ('RainbowDashBuildStamp-' + [Guid]::NewGuid().ToString('N') + '.cs')
$stampCode = @"
using System.Reflection;
[assembly: AssemblyMetadata("RainbowDashCommit", "$safeCommit")]
[assembly: AssemblyMetadata("RainbowDashBranch", "$safeBranch")]
[assembly: AssemblyMetadata("RainbowDashReleaseTag", "$safeReleaseTag")]
[assembly: AssemblyMetadata("RainbowDashBuiltUtc", "$builtUtc")]
"@
Set-Content -LiteralPath $stampFile -Value $stampCode -Encoding UTF8
try {
    $taskArguments = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001', ('/out:' + $taskOutExe))
    $taskArguments += $taskReferences | ForEach-Object { '/reference:' + $_ }
    $taskIcon = Join-Path $taskRoot 'assets\rainbow.ico'
    if (Test-Path -LiteralPath $taskIcon) { $taskArguments += '/win32icon:' + $taskIcon }
    $taskManifest = Join-Path $taskRoot 'RainbowDash.manifest'
    if (Test-Path -LiteralPath $taskManifest) { $taskArguments += '/win32manifest:' + $taskManifest }
    $taskArguments += Get-ChildItem -LiteralPath (Join-Path $taskRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
    $taskArguments += $stampFile
    & $taskCompiler @taskArguments
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
} finally {
    Remove-Item -LiteralPath $stampFile -Force -ErrorAction SilentlyContinue
}
Write-Output ('Built: ' + $taskOutExe)
