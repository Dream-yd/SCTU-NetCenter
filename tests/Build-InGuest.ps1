#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Dependencies,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Assert-VmDesktop.ps1')
$project = Split-Path -Parent $PSScriptRoot
$cache = (Resolve-Path -LiteralPath $Dependencies).Path
foreach ($relative in 'dotnet\dotnet.exe','nuget','runtime') {
    if (-not (Test-Path -LiteralPath (Join-Path $cache $relative))) { throw "Missing offline dependency: $relative" }
}
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('artifacts\guest-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Use a new output directory.' }
New-Item -ItemType Directory -Path $output | Out-Null

# Limit all SDK and package settings to this PowerShell process.
$settings = @{
    DOTNET_ROOT = (Join-Path $cache 'dotnet')
    PATH = (Join-Path $cache 'dotnet') + ';' + $env:PATH
    DOTNET_CLI_HOME = (Join-Path $output 'cli')
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_NOLOGO = '1'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = '1'
    NUGET_PACKAGES = (Join-Path $output 'packages')
    RestoreSources = (Join-Path $cache 'nuget')
    NuGetAudit = 'false'
}
$saved = @{}
try {
    foreach ($key in $settings.Keys) {
        $saved[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $settings[$key])
    }
    $destination = Join-Path $output 'release'
    & (Join-Path $project 'tools\Build-Release.ps1') -OutputDirectory $destination -BundlePython -RuntimeCache (Join-Path $cache 'runtime')
    & dotnet run --project (Join-Path $PSScriptRoot 'DesktopChecks.csproj') -- (Join-Path $output 'screens')
    if ($LASTEXITCODE) { throw 'Desktop and rendering checks failed.' }
    & (Join-Path $PSScriptRoot 'Run-VmAcceptance.ps1') -ApplicationDirectory (Join-Path $destination 'app')
    Write-Output "Guest build, layout and portable checks passed. Output: $output"
} finally {
    foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key]) }
}
