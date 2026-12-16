function Start-GptProbe {
    if ($script:GptPs) { return }
    $ps = [powershell]::Create()
    $null = $ps.AddScript({
            param($url, $timeoutMs)
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            function Done($ok, $code) {
                $sw.Stop()
                [pscustomobject]@{ Ok = $ok; Code = $code; Ms = [int]$sw.Elapsed.TotalMilliseconds }
            }
            try {
                $req = [System.Net.HttpWebRequest]::Create($url)
                $req.Method = 'HEAD'
                $req.AllowAutoRedirect = $false
                $req.Timeout = $timeoutMs
                $req.ReadWriteTimeout = $timeoutMs
                $req.Proxy = $null
                $req.UserAgent = 'NetCenter/1.0'
                $resp = $req.GetResponse()
                $code = [int]$resp.StatusCode
                $resp.Close()
                return (Done $true $code)
            }
            catch [System.Net.WebException] {
                $r = $_.Exception.Response
                if ($r) {
                    $code = [int]$r.StatusCode
                    $r.Close()
                    # 401/403/503 = 被 Cloudflare 挑战，但链路是通的
                    return (Done $true $code)
                }
                return (Done $false 0)
            }
            catch { return (Done $false 0) }
        }).AddArgument($Cfg.gptUrl).AddArgument(3000)
    $script:GptPs = $ps
    $script:GptAsync = $ps.BeginInvoke()
}

function Update-GptProbe {
    if (-not $script:GptPs -or -not $script:GptAsync) { return }
    if (-not $script:GptAsync.IsCompleted) { return }
    try {
        $out = $script:GptPs.EndInvoke($script:GptAsync)
        if ($out -and $out.Count -gt 0 -and $out[0]) {
            $r = $out[0]
            $script:GptResult = [pscustomobject]@{
                Ok = [bool]$r.Ok; Code = [int]$r.Code; Ms = [int]$r.Ms; At = Get-Date
            }
        }
    }
    catch { }
    finally {
        try { $script:GptPs.Dispose() } catch { }
        $script:GptPs = $null
        $script:GptAsync = $null
    }
}

# ---------------------------------------------------------------- 出口 IP 探测（异步）
#
# 只读取展示所需的地址。未开启 TUN 时跳过代理出口请求。
function Start-EgressProbe {
    param([bool]$Tun)
    if ($script:EgPs) { return }
    $ps = [powershell]::Create()
    $null = $ps.AddScript({
            param($directUrl, $proxyUrl, $timeoutMs, $tun)
            function GetBody($url) {
                $resp = $reader = $null
                try {
                    $req = [System.Net.HttpWebRequest]::Create($url)
                    $req.Timeout = $timeoutMs
                    $req.ReadWriteTimeout = $timeoutMs
                    $req.AllowAutoRedirect = $false
                    $req.Proxy = $null
                    $req.UserAgent = 'NetCenter/1.0'
                    $resp = $req.GetResponse()
                    if ([int]$resp.StatusCode -ne 200 -or $resp.ContentLength -gt 8192) { return '' }
                    $reader = [IO.StreamReader]::new($resp.GetResponseStream())
                    $buffer = [char[]]::new(8193)
                    $count = $reader.ReadBlock($buffer, 0, $buffer.Length)
                    if ($count -gt 8192) { return '' }
                    return [string]::new($buffer, 0, $count)
                }
                catch [Net.WebException] {
                    if ($_.Exception.Response) { $_.Exception.Response.Close() }
                    return ''
                }
                catch { return '' }
                finally {
                    if ($reader) { $reader.Dispose() }
                    if ($resp) { $resp.Close() }
                }
            }
            function Address([string]$text) {
                $ip = $null
                if ($text -match '^[0-9a-f:.]+$' -and ($text.Contains(':') -or $text -match '^([0-9]{1,3}\.){3}[0-9]{1,3}$') -and
                    [Net.IPAddress]::TryParse($text, [ref]$ip)) { return $ip.ToString() }
                return ''
            }
            $direct = $proxy = ''
            $body = GetBody $directUrl
            if ($body -match '(?<![0-9.])([0-9]{1,3}(?:\.[0-9]{1,3}){3})(?![0-9.])') {
                $direct = Address $Matches[1]
            }
            if ($tun) {
                try {
                    $data = GetBody $proxyUrl | ConvertFrom-Json -ErrorAction Stop
                    $proxy = Address $data.ip
                } catch { }
            }
            [pscustomobject]@{ Direct = $direct; Proxy = $proxy }
        }).AddArgument($Cfg.directIpUrl).AddArgument($Cfg.proxyIpUrl).AddArgument(3500).AddArgument($Tun)
    $script:EgPs = $ps
    $script:EgAsync = $ps.BeginInvoke()
}

function Update-EgressProbe {
    if (-not $script:EgPs -or -not $script:EgAsync) { return }
    if (-not $script:EgAsync.IsCompleted) { return }
    try {
        $out = $script:EgPs.EndInvoke($script:EgAsync)
        if ($out -and $out.Count -gt 0 -and $out[0]) {
            $r = $out[0]
            $script:EgResult = [pscustomobject]@{
                Direct = [string]$r.Direct
                Proxy  = [string]$r.Proxy
                At     = Get-Date
            }
        }
    }
    catch { }
    finally {
        try { $script:EgPs.Dispose() } catch { }
        $script:EgPs = $null
        $script:EgAsync = $null
    }
}

# 对纯 IP 发一个不跟随跳转的请求：被 302 到门户 = 当前网卡未授权；正常响应 = 已放行
function Get-Probe {
    try {
        $req = [System.Net.HttpWebRequest]::Create($Cfg.probeUrl)
        $req.AllowAutoRedirect = $false
        $req.Timeout = 1200
        $req.ReadWriteTimeout = 1200
        $req.Proxy = $null
        $req.UserAgent = 'NetCenter/1.0'
        $resp = $req.GetResponse()
        $code = [int]$resp.StatusCode
        $loc = [string]$resp.Headers['Location']
        $resp.Close()
        return [pscustomobject]@{ Code = $code; Location = $loc; Reachable = $true }
    }
    catch [System.Net.WebException] {
        $r = $_.Exception.Response
        if ($r) {
            $code = [int]$r.StatusCode
            $loc = [string]$r.Headers['Location']
            $r.Close()
            return [pscustomobject]@{ Code = $code; Location = $loc; Reachable = $true }
        }
        return [pscustomobject]@{ Code = 0; Location = ''; Reachable = $false }
    }
    catch {
        return [pscustomobject]@{ Code = 0; Location = ''; Reachable = $false }
    }
}


function Reset-ExternalProbes {
    foreach ($worker in @($script:GptPs, $script:EgPs)) {
        if ($worker) {
            try { $worker.Stop() } finally { $worker.Dispose() }
        }
    }
    $script:GptPs = $script:GptAsync = $script:GptResult = $null
    $script:EgPs = $script:EgAsync = $script:EgResult = $null
}

function Get-ExternalState {
    param($Now, [bool]$Tun)
    if ($Cfg.externalProbes -ne $true) {
        return @{ Gpt = @{ Text = '已关闭' }; Egress = @{ Disabled = $true } }
    }
    Update-GptProbe
    Update-EgressProbe
    $g = $script:GptResult
    if (-not $Tun) { $gptText = 'TUN 未开' }
    else {
        if (-not $g -or ($Now - $g.At).TotalSeconds -ge $Cfg.gptSeconds) { Start-GptProbe }
        if (-not $g) { $gptText = '检测中…' }
        elseif ($g.Ok) { $gptText = "$($g.Ms)ms" }
        else { $gptText = '不可达' }
    }
    $eg = $script:EgResult
    if (-not $eg -or ($Now - $eg.At).TotalSeconds -ge $Cfg.egressSeconds) { Start-EgressProbe $Tun }
    return @{
        Gpt = @{ Ok = [bool]($Tun -and $g -and $g.Ok); Ms = $(if ($Tun -and $g) { $g.Ms } else { -1 }); Text = $gptText }
        Egress = @{
            Direct = [string]$eg.Direct
            Proxy = [string]$eg.Proxy
            Completed = [bool]$eg
        }
    }
}
