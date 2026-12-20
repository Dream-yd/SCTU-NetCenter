# 带计时的 TCP 连接（门户延迟用）。Ok=能否连上，Ms=耗时
function Test-TcpTimed {
    param([string]$Target, [int]$Port, [int]$TimeoutMs = 600)
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $c = New-Object System.Net.Sockets.TcpClient
    try {
        $ok = $c.ConnectAsync($Target, $Port).Wait($TimeoutMs)
        $sw.Stop()
        if ($ok) { return [pscustomobject]@{ Ok = $true; Ms = [int]$sw.Elapsed.TotalMilliseconds } }
        return [pscustomobject]@{ Ok = $false; Ms = $TimeoutMs }
    }
    catch { return [pscustomobject]@{ Ok = $false; Ms = $TimeoutMs } }
    finally { $c.Close() }
}

# 字节/秒 → 自适应单位
function Format-Rate {
    param([double]$BytesPerSec = -1)
    if ($BytesPerSec -lt 0) { return '--' }
    if ($BytesPerSec -lt 1024) { return ('{0:N0} B/s' -f $BytesPerSec) }
    if ($BytesPerSec -lt 1048576) { return ('{0:N0} KB/s' -f ($BytesPerSec / 1024)) }
    if ($BytesPerSec -lt 1073741824) { return ('{0:N1} MB/s' -f ($BytesPerSec / 1048576)) }
    return ('{0:N2} GB/s' -f ($BytesPerSec / 1073741824))
}

# 实时网速：累计字节 → 每秒速率（用上一次采样做差分）
function Get-SpeedSample {
    $missing = [pscustomobject]@{ RxText = '--'; TxText = '--'; Rx = -1; Tx = -1 }
    if (-not $script:SpeedNics) {
        $script:SpeedPrev = $null
        return $missing
    }
    $rx = [long]0; $tx = [long]0
    $counters = @{}
    $index = 0
    $reset = $false
    foreach ($ni in $script:SpeedNics) {
        try {
            $st = $ni.GetIPv4Statistics()
            if ($null -eq $st.BytesReceived -or $null -eq $st.BytesSent) { throw 'Missing interface counters' }
            $received = [long]$st.BytesReceived
            $sent = [long]$st.BytesSent
            if ($received -lt 0 -or $sent -lt 0) { throw 'Invalid interface counters' }
            $key = if ($ni.Id) { [string]$ni.Id } else { "index-$index" }
            $previousNic = if ($script:SpeedPrev) { $script:SpeedPrev.Counters[$key] }
            if (-not $previousNic -or $received -lt $previousNic.Rx -or $sent -lt $previousNic.Tx) { $reset = $true }
            $counters[$key] = @{ Rx = $received; Tx = $sent }
            $index++
            $rx += $received
            $tx += $sent
        }
        catch {
            # A partial total would cause a false spike when this adapter comes back.
            $script:SpeedPrev = $null
            return $missing
        }
    }
    $now = [Diagnostics.Stopwatch]::GetTimestamp()
    $previous = $script:SpeedPrev
    $script:SpeedPrev = @{ Rx = $rx; Tx = $tx; At = $now; Counters = $counters }
    if (-not $previous -or $reset -or $previous.Counters.Count -ne $counters.Count) { return $missing }
    $secs = ($now - $previous.At) / [double][Diagnostics.Stopwatch]::Frequency
    if ($secs -le 0.2) { return $missing }
    $dRx = ($rx - $previous.Rx) / $secs
    $dTx = ($tx - $previous.Tx) / $secs
    return [pscustomobject]@{
        RxText = Format-Rate $dRx
        TxText = Format-Rate $dTx
        Rx = $dRx
        Tx = $dTx
        MeasuredAt = [DateTimeOffset]::Now.ToString('o')
        ReceivedBytes = $rx - $previous.Rx
        SentBytes = $tx - $previous.Tx
    }
}

function Get-LinkState {
    # 纯 .NET（IP Helper API）枚举网卡：约 40ms，比 Get-NetAdapter + Get-NetIPAddress
    # + Get-NetRoute 那套 CIM 查询（约 180ms）快 4 倍多。
    $r = [pscustomobject]@{
        EthUp = $false; EthIp = ''; EthName = ''
        WifiUp = $false; WifiIp = ''; WifiName = ''; Ssid = ''
        DefaultRoute = ''; CampusIps = @(); CampusHint = $false; Summary = ''; Sig = ''
    }
    $ethGw = ''; $wifiGw = ''
    $speedNics = @()
    $ips = @()

    foreach ($ni in [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
        if ($ni.OperationalStatus -ne 'Up') { continue }
        $type = $ni.NetworkInterfaceType
        if ($type -ne 'Ethernet' -and $type -ne 'Wireless80211') { continue }

        # 排掉虚拟网卡（Hyper-V / VMware / TAP / VPN / 蓝牙 / TUN）
        $desc = [string]$ni.Description
        if ($desc -match 'Virtual|Hyper-V|VMware|TAP|Loopback|Sangfor|Bluetooth|Mihomo|Meta|Tunnel|VPN') { continue }

        $props = $ni.GetIPProperties()
        $ip = ''
        foreach ($u in $props.UnicastAddresses) {
            if ($u.Address.AddressFamily -eq 'InterNetwork' -and $u.Address.IPAddressToString -notlike '169.254.*') {
                $ips += $u.Address.IPAddressToString
                if (-not $ip) { $ip = $u.Address.IPAddressToString }
            }
        }
        $gw = ''
        foreach ($g in $props.GatewayAddresses) {
            if ($g.Address.AddressFamily -eq 'InterNetwork') { $gw = $g.Address.IPAddressToString; break }
        }

        if ($type -eq 'Ethernet') {
            $r.EthUp = $true; $r.EthIp = $ip; $r.EthName = $ni.Name; $ethGw = $gw
        }
        else {
            $r.WifiUp = $true; $r.WifiIp = $ip; $r.WifiName = $ni.Name; $wifiGw = $gw
        }
        if ($ip) { $speedNics += $ni }
    }

    # 展示网关候选，有线优先。实际出站接口还受系统路由和分流规则影响。
    if ($r.EthUp -and $ethGw) { $r.DefaultRoute = "$($r.EthName) → $ethGw" }
    elseif ($r.WifiUp -and $wifiGw) { $r.DefaultRoute = "$($r.WifiName) → $wifiGw" }

    # SSID 要查 CIM（约 25ms），缓存 30 秒或换网时再查
    if ($r.WifiUp) {
        $stale = ($script:SsidFor -ne $r.WifiIp) -or
                 (-not $script:SsidAt) -or
                 (((Get-Date) - $script:SsidAt).TotalSeconds -gt 30)
        if ($stale) {
            try {
                $p = Get-NetConnectionProfile -ErrorAction Stop |
                     Where-Object { $_.InterfaceAlias -eq $r.WifiName } | Select-Object -First 1
                $script:CachedSsid = if ($p) { $p.Name } else { '' }
            }
            catch { $script:CachedSsid = '' }
            $script:SsidFor = $r.WifiIp
            $script:SsidAt = Get-Date
        }
        $r.Ssid = [string]$script:CachedSsid
        $r.CampusHint = $r.Ssid -match '^SCTU( [0-9]+)?$'
    } else { $script:SsidAt = $null }

    $r.CampusIps = @($ips | Where-Object {
            $probeIp = $_
            ($Cfg.campusPrefixes | Where-Object { $probeIp.StartsWith($_) })
        })

    $nicKey = ($speedNics | ForEach-Object { $_.Id } | Sort-Object) -join '|'
    if ($script:SpeedKey -ne $nicKey) {
        $script:SpeedPrev = $null
        $script:SpeedKey = $nicKey
    }
    $script:SpeedNics = $speedNics

    $parts = @()
    if ($r.EthUp) { $parts += "有线 $($r.EthIp)" }
    if ($r.WifiUp) { $parts += "WiFi $($r.Ssid) $($r.WifiIp)" }
    if ($parts.Count -eq 0) { $parts += '无链路' }
    $r.Summary = ($parts -join ' ＋ ')
    $r.Sig = "$($r.EthUp):$($r.EthIp)|$($r.WifiUp):$($r.WifiIp)|$($r.Ssid)|$($r.DefaultRoute)|$(($ips | Sort-Object) -join ',')"
    return $r
}
