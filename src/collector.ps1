#Requires -Version 5.1
# Writes one UTF-8 JSON object per line. No actions or authentication run here.
[CmdletBinding()]
param([switch]$Once, [int]$ParentPid = 0, [long]$ParentStartTicks = 0, [switch]$Offline)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
if ($PSVersionTable.PSEdition -eq 'Core') { throw '请使用 Windows PowerShell 5.1。' }

$Cfg = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'config.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach ($key in 'refreshSeconds','linkSeconds','probeSeconds','gptSeconds','egressSeconds') {
    $interval = $Cfg.$key
    if ($interval -isnot [int] -and $interval -isnot [long] -or $interval -lt 1 -or $interval -gt 3600) {
        throw "配置项 $key 必须为 1 到 3600 之间的整数。"
    }
}
if ($Cfg.externalProbes -isnot [bool]) { throw 'externalProbes 必须是布尔值。' }
if ($env:NETCENTER_PAUSE_EXTERNAL -eq '1') { $Cfg.externalProbes = $false }
if ($env:NETCENTER_REFRESH_SECONDS -in '1','2','5') { $Cfg.refreshSeconds = [int]$env:NETCENTER_REFRESH_SECONDS }
$data = if ($env:NETCENTER_DATA_DIR) { $env:NETCENTER_DATA_DIR } else { Join-Path $env:USERPROFILE '.netcenter-next' }
$campus = if ($env:NETCENTER_CAMPUS_DIR) { $env:NETCENTER_CAMPUS_DIR } else { Join-Path $data 'campus' }
$hotspot = if ($env:NETCENTER_HOTSPOT_DIR) { $env:NETCENTER_HOTSPOT_DIR } else { Join-Path $data 'hotspot' }
$Cfg | Add-Member -NotePropertyName campusDir -NotePropertyValue $campus -Force
$Cfg | Add-Member -NotePropertyName hotspotDir -NotePropertyValue $hotspot -Force
$Offline = $Offline -or $env:NETCENTER_OFFLINE -eq '1'
if (-not $Offline) {
    . (Join-Path $PSScriptRoot 'network_link.ps1')
    . (Join-Path $PSScriptRoot 'windows_services.ps1')
    . (Join-Path $PSScriptRoot 'external_probes.ps1')
}

function Get-PortalState {
    param($Link)
    $onCampus = ($Link.CampusIps.Count -gt 0)
    # TUN can accept a TCP connection even when the private portal is unreachable.
    # Require a campus address before interpreting probes as campus authorization.
    if (-not $onCampus) {
        return [pscustomobject]@{
            Code = 'offcampus'; Text = '非校园网'; Ms = -1
            Detail = '未检测到校园网段 IP，无需校园认证'; Severity = 'idle'
        }
    }
    $tcp = Test-TcpTimed -Target $Cfg.portal -Port 80 -TimeoutMs 350
    if (-not $tcp.Ok) {
        return [pscustomobject]@{
            Code = 'offcampus'; Text = '门户不可达'; Ms = -1
            Detail = '当前不在校园网（或链路未就绪）'; Severity = 'warn'
        }
    }
    $p = Get-Probe
    if (-not $p.Reachable) {
        return [pscustomobject]@{
            Code = 'blocked'; Text = '门户可达但外网不通'; Ms = $tcp.Ms
            Detail = "探测 $($Cfg.probeUrl) 无响应"; Severity = 'err'
        }
    }
    if ($p.Code -eq 302 -or $p.Location -match 'eportal|wlanuserip') {
        return [pscustomobject]@{
            Code = 'walled'; Text = '未授权（被拦到门户）'; Ms = $tcp.Ms
            Detail = '这块网卡的 IP 还没通过认证'; Severity = 'warn'
        }
    }
    return [pscustomobject]@{
        Code = 'authorized'; Text = '已放行'; Ms = $tcp.Ms
        Detail = "探测返回 HTTP $($p.Code)"; Severity = 'ok'
    }
}

function Get-OverallState {
    param($Link, $Portal, $Session, $Hotspot, $Clash)
    if (-not $Link.EthUp -and -not $Link.WifiUp) { return 'err' }
    if ($Portal.Severity -eq 'err' -or ($Portal.Code -eq 'walled' -and $Session.State -eq 'action')) { return 'err' }
    if (-not $Link.EthIp -and -not $Link.WifiIp) { return 'warn' }
    if ($Portal.Severity -eq 'warn' -or $Clash.CampusGuard -eq 'Pending') { return 'warn' }
    if ($Link.CampusHint -or $Link.CampusIps.Count -or $Clash.CampusGuard -eq 'Locked') {
        if (-not $Link.CampusIps.Count -or $Clash.CampusGuard -ne 'Locked' -or
            -not $Clash.Core -or $Clash.Tun -ne $false) { return 'warn' }
    }
    if ($Hotspot.Desired -and $Hotspot.State -ne $Hotspot.Desired -and -not $Hotspot.Manual) { return 'warn' }
    return 'ok'
}

function Get-AllState {
    param([switch]$ForceProbe)

    $now = Get-Date

    # 1) 网卡快照：每 linkSeconds 采一次（40ms/2s）
    $linkFresh = $script:CachedLink -and $script:LinkAt -and
                 ((($now - $script:LinkAt).TotalSeconds) -lt [double]$Cfg.linkSeconds)
    if ($linkFresh) {
        $link = $script:CachedLink
    }
    else {
        $link = Get-LinkState
        $script:CachedLink = $link
        $script:LinkAt = $now
    }

    # 2) 廉价指纹：每秒都算（9ms）
    $sig = Get-QuickSig

    # 3) 什么时候真的要探测：强制 / 指纹变 / 链路变 / 到点了
    $linkChanged = $script:LastLinkSig -and ($link.Sig -ne $script:LastLinkSig)
    $sigChanged = $script:LastSig -and ($sig -ne $script:LastSig)
    $probeDue = $ForceProbe -or
                (-not $script:CachedProbe) -or
                $linkChanged -or $sigChanged -or
                (-not $script:ProbeAt) -or
                ((($now - $script:ProbeAt).TotalSeconds) -ge [double]$Cfg.probeSeconds)

    $guard = Get-ClashGuardState
    # Read the setting alongside the lock event, independently of the slower portal checks.
    if ($probeDue -or $guard -eq 'Locked' -or $guard -ne $script:CachedClash.CampusGuard) {
        $script:CachedClash = Get-ClashState
    }
    $clash = $script:CachedClash
    $clash.CampusGuard = $guard
    $pauseExternal = $link.CampusHint -or $link.CampusIps.Count -gt 0 -or $guard -in 'Pending', 'Locked'
    if ($linkChanged -or $script:PreviousTun -ne $clash.Tun -or $script:ExternalPaused -ne $pauseExternal) {
        Reset-ExternalProbes
    }
    $script:PreviousTun = $clash.Tun
    $script:ExternalPaused = $pauseExternal

    if ($probeDue) {
        $script:CachedProbe = Get-PortalState -Link $link
        $script:CachedSess = Get-CampusSession
        $script:CachedHot = Get-HotspotState
        $script:CachedHot | Add-Member -NotePropertyName Desired -NotePropertyValue (Get-HotspotDesired $link) -Force
        $script:ProbeAt = $now
        $script:LastSig = $sig
        $script:LastLinkSig = $link.Sig
    }

    $portal = $script:CachedProbe
    $sess = $script:CachedSess
    $hot = $script:CachedHot
    $overall = Get-OverallState $link $portal $sess $hot $clash

    # 实时网速：每秒都算（不进缓存，才能看到瞬时速率）
    $speed = Get-SpeedSample

    if ($pauseExternal) {
        $external = @{
            Gpt = @{ Text = $(if ($Cfg.externalProbes) { '校园保护期间暂停探测' } else { '已关闭' }) }
            Egress = @{ Disabled = $true; CampusPaused = [bool]$Cfg.externalProbes }
        }
    } elseif ($link.EthIp -or $link.WifiIp) {
        $external = Get-ExternalState $now ([bool]$clash.Tun)
    } else {
        $external = @{ Gpt = @{ Text = '无网络' }; Egress = @{ Completed = $true; Disabled = (-not $Cfg.externalProbes) } }
    }
    return [pscustomobject]@{
        When = $now; Link = $link; Portal = $portal; Session = $sess
        Hotspot = $hot; Clash = $clash; Overall = $overall; Speed = $speed
        Gpt = $external.Gpt; Egress = $external.Egress
    }
}

function Get-OfflineState {
    return [pscustomobject]@{
        When = Get-Date; Overall = 'idle'
        Link = @{ Sig = 'offline'; Summary = '离线预览'; CampusIps = @() }
        Portal = @{ Code = 'offcampus'; Text = '未连接校园网'; Ms = -1; Severity = 'idle' }
        Hotspot = @{ State = 'Unknown'; Clients = 0 }; Clash = @{}; Session = @{}
        Speed = @{ RxText = '--'; TxText = '--' }; Gpt = @{ Text = '已关闭' }; Egress = @{ Disabled = $true }
    }
}

function Test-Owner {
    if ($ParentPid -le 0) { return $true }
    try {
        $owner = [Diagnostics.Process]::GetProcessById($ParentPid)
        return (-not $owner.HasExited -and $owner.StartTime.ToUniversalTime().Ticks -eq $ParentStartTicks)
    } catch { return $false }
    finally { if ($owner) { $owner.Dispose() } }
}

try {
    while (Test-Owner) {
        $snapshot = if ($Offline) { Get-OfflineState } else { Get-AllState }
        $snapshot | Add-Member -NotePropertyName RefreshSeconds -NotePropertyValue $Cfg.refreshSeconds -Force
        $snapshot | Add-Member -NotePropertyName ProbeSeconds -NotePropertyValue $Cfg.probeSeconds -Force
        [Console]::Out.WriteLine(($snapshot | ConvertTo-Json -Depth 8 -Compress))
        [Console]::Out.Flush()
        if ($Once) { break }
        for ($i = 0; $i -lt $Cfg.refreshSeconds; $i++) {
            Start-Sleep -Seconds 1
            if (-not (Test-Owner)) { break }
        }
    }
} finally {
    if (-not $Offline) { Reset-ExternalProbes }
}
