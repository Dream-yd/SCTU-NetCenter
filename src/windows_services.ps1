# ---- WinRT（移动热点状态）
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager, Windows.Networking.NetworkOperators, ContentType = WindowsRuntime]
$null = [Windows.Networking.Connectivity.NetworkInformation, Windows.Networking.Connectivity, ContentType = WindowsRuntime]

function Get-HotspotState {
    $r = [pscustomobject]@{ State = 'Unknown'; Clients = 0; Manual = '' }
    try {
        $inet = [Windows.Networking.Connectivity.NetworkInformation]::GetInternetConnectionProfile()
        if ($inet) {
            $mgr = [Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager]::CreateFromConnectionProfile($inet)
            $r.State = [string]$mgr.TetheringOperationalState
            $r.Clients = $mgr.ClientCount
        }
        else { $r.State = 'NoInternet' }
    }
    catch { $r.State = 'Error' }

    $sj = Join-Path $Cfg.hotspotDir 'state.json'
    if (Test-Path -LiteralPath $sj) {
        try {
            $s = Get-Content -LiteralPath $sj -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($s.Manual) { $r.Manual = [string]$s.Manual }
        }
        catch { }
    }
    return $r
}

function Get-ClashGuardState {
    foreach ($entry in @('Ready', 'Pending', 'Campus')) {
        $handle = $null
        try {
            if (-not [Threading.EventWaitHandle]::TryOpenExisting("Local\NetCenter.ClashGuard.$entry",
                    [Security.AccessControl.EventWaitHandleRights]::Synchronize, [ref]$handle)) {
                return 'Unavailable'
            }
            if ($entry -eq 'Ready' -and -not $handle.WaitOne(0)) { return 'Pending' }
            if ($entry -eq 'Pending' -and $handle.WaitOne(0)) { return 'Pending' }
            if ($entry -eq 'Campus' -and $handle.WaitOne(0)) { return 'Locked' }
        }
        catch [System.UnauthorizedAccessException] { return 'Unavailable' }
        finally { if ($handle) { $handle.Dispose() } }
    }
    return 'OffCampus'
}

function Get-ClashState {
    $r = [pscustomobject]@{ Core = $false; Tun = $null; CampusGuard = 'Unavailable' }
    $r.Core = [bool](Get-Process verge-mihomo -ErrorAction SilentlyContinue)
    $vy = Join-Path $env:APPDATA 'io.github.clash-verge-rev.clash-verge-rev\verge.yaml'
    if (Test-Path $vy) {
        try {
            $line = Select-String -LiteralPath $vy -Pattern '^enable_tun_mode:\s*(true|false)\s*(?:#.*)?$' -Encoding UTF8 | Select-Object -First 1
            if ($line) { $r.Tun = ($line.Matches[0].Groups[1].Value -eq 'true') }
        }
        catch { }
    }
    return $r
}

function Get-QuickSig {
    $parts = @()
    foreach ($f in @(
            (Join-Path $Cfg.campusDir 'query_cache.txt'),
            (Join-Path $Cfg.campusDir 'last_state.txt'),
            (Join-Path $Cfg.hotspotDir 'config.json'),
            (Join-Path $Cfg.hotspotDir 'state.json'))) {
        try {
            $fi = [System.IO.FileInfo]::new($f)
            if ($fi.Exists) { $parts += ('{0}:{1}' -f $fi.Length, $fi.LastWriteTimeUtc.Ticks) }
            else { $parts += '-' }
        }
        catch { $parts += '?' }
    }
    $parts += [string][bool](Get-Process verge-mihomo -ErrorAction SilentlyContinue)
    return ($parts -join '|')
}


function Get-CampusSession {
    # The dashboard only needs these two fields. Keep account, MAC and logs out of IPC.
    $result = [pscustomobject]@{ State = ''; SessionIp = '' }
    try {
        $state = [IO.File]::ReadAllText((Join-Path $Cfg.campusDir 'last_state.txt')).Trim()
        if ($state -eq 'action') { $result.State = 'action' }
    } catch { }
    try {
        $raw = [IO.File]::ReadAllText((Join-Path $Cfg.campusDir 'query_cache.txt'))
        if ($raw -match 'wlanuserip=([0-9.]+)') { $result.SessionIp = $Matches[1] }
    } catch { }
    return $result
}

function Get-HotspotDesired {
    param($Link)
    try {
        $policy = [IO.File]::ReadAllText((Join-Path $Cfg.hotspotDir 'config.json')) | ConvertFrom-Json
        if ($policy.Enabled -isnot [bool] -or -not $policy.Enabled) { return '' }
        $target = if ($Link.EthUp -and $Link.EthIp) { $policy.OnEthernet }
                  elseif ($Link.WifiUp -and $Link.WifiIp) { $policy.OnWifi }
                  else { $policy.NoLink }
        if ($target -eq 'on') { return 'On' }
        if ($target -eq 'off') { return 'Off' }
    } catch { }
    return ''
}
