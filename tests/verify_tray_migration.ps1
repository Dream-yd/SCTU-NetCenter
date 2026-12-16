$ErrorActionPreference='Stop'
$global:NetCenterFakeTray=[pscustomobject]@{TaskName='NetCenter';Settings=[pscustomobject]@{Enabled=$true};Actions=@([pscustomobject]@{Execute='wscript.exe';Arguments='"E:\NetCenter\Start-NetCenter.vbs"';WorkingDirectory=''})}
function Get-ScheduledTask {param([string]$TaskName) return $global:NetCenterFakeTray}
function New-ScheduledTaskAction {param([string]$Execute,[string]$Argument,[string]$WorkingDirectory) return [pscustomobject]@{Execute=$Execute;Arguments=$Argument;WorkingDirectory=$WorkingDirectory}}
function Set-ScheduledTask {param([string]$TaskName,$Action) $global:NetCenterFakeTray.Actions=@($Action); return $global:NetCenterFakeTray}
$base=Join-Path $env:TEMP ('netcenter-tray-test-'+[guid]::NewGuid().ToString('N')); New-Item -ItemType Directory -Path $base | Out-Null
$installer=Join-Path (Split-Path $PSScriptRoot -Parent) 'tools\Install-Tray.ps1'
$exe=$env:NETCENTER_TEST_EXE
if (-not $exe) { $exe=Join-Path (Split-Path $PSScriptRoot -Parent) 'app\bin\Debug\net8.0-windows\NetCenter.exe' }
& $installer -Apply -AppPath $exe -DataRoot $base | Out-Null
if($global:NetCenterFakeTray.Actions[0].Execute -notmatch 'wscript' -or $global:NetCenterFakeTray.Actions[0].Arguments -notmatch 'Start-NetCenter\.vbs'){throw 'Tray task not switched to detached launcher'}
$backup=(Get-ChildItem -LiteralPath $base -Directory | Select-Object -First 1).FullName
& $installer -Apply -AppPath $exe -DataRoot $base | Out-Null
if (@(Get-ChildItem -LiteralPath $base -Directory).Count -ne 1) { throw 'Repeated apply created a redundant backup' }
& $installer -Restore $backup -DataRoot $base | Out-Null
if($global:NetCenterFakeTray.Actions[0].Execute -ne 'wscript.exe'){throw 'Tray task not restored'}
