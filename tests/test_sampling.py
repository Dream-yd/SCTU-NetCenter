"""Probe only loopback fixtures and fabricated network interfaces."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import subprocess
from threading import Thread
import unittest

ROOT = Path(__file__).resolve().parents[1]


def run_ps(script, **values):
    source = """
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
. (Join-Path $env:SOURCE 'external_probes.ps1')
. (Join-Path $env:SOURCE 'network_link.ps1')
""" + script
    result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy",
                             "Bypass", "-Command", source], env=dict(os.environ, SOURCE=str(ROOT / "src"), **values),
                            capture_output=True, timeout=20)
    if result.returncode:
        raise AssertionError(result.stderr.decode(errors="replace"))
    return json.loads(result.stdout)


class SampleTests(unittest.TestCase):
    def test_counter_read_failure_must_not_create_a_recovery_spike(self):
        samples = run_ps("""
$nic = [pscustomobject]@{ Total=123456789000; Broken=$false }
$nic | Add-Member ScriptMethod GetIPv4Statistics {
    if ($this.Broken) { throw 'temporary outage' }
    @{ BytesReceived=$this.Total; BytesSent=$this.Total }
}
$script:SpeedNics = @($nic)
function NextSample { Start-Sleep -Milliseconds 250; (Get-SpeedSample).Rx }
$first = Get-SpeedSample
$nic.Total += 1024
$healthy = NextSample
$nic.Broken = $true
$lost = NextSample
$nic.Broken = $false
$recovered = NextSample
$nic.Total += 1024
$resumed = NextSample
$nic.Total = 3
$reset = NextSample
@($first.Rx, $healthy, $lost, $recovered, $resumed, $reset) | ConvertTo-Json -Compress
""")
        self.assertEqual(samples[0], -1)
        self.assertTrue(0 < samples[1] < 6000)
        self.assertEqual(samples[2:4], [-1, -1])
        self.assertTrue(0 < samples[4] < 6000)
        self.assertEqual(samples[5], -1)

    def test_per_interface_reset_is_not_hidden_by_a_second_adapter(self):
        samples = run_ps("""
function New-SampleNic([string]$id) {
    $nic = [pscustomobject]@{ Id=$id; Rx=[long]10000; Tx=[long]5000 }
    $nic | Add-Member ScriptMethod GetIPv4Statistics { @{BytesReceived=$this.Rx;BytesSent=$this.Tx} }
    return $nic
}
$a=New-SampleNic 'a'
$b=New-SampleNic 'b'
$script:SpeedNics=@($a,$b)
$first=Get-SpeedSample
Start-Sleep -Milliseconds 260
$a.Rx+=1024; $b.Rx+=512; $b.Tx+=300
$valid=Get-SpeedSample
Start-Sleep -Milliseconds 260
$a.Rx=0; $b.Rx+=50000
$reset=Get-SpeedSample
Start-Sleep -Milliseconds 260
$a.Rx+=15; $a.Tx+=9
$resume=Get-SpeedSample
@($first,$valid,$reset,$resume) | ConvertTo-Json -Compress
""")
        self.assertNotIn("ReceivedBytes", samples[0])
        self.assertEqual((samples[1]["ReceivedBytes"], samples[1]["SentBytes"]), (1536, 300))
        self.assertRegex(samples[1]["MeasuredAt"], r"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d")
        self.assertNotIn("ReceivedBytes", samples[2])
        self.assertEqual(samples[2]["Rx"], -1)
        self.assertEqual((samples[3]["ReceivedBytes"], samples[3]["SentBytes"]), (15, 9))

    def test_egress_only_uses_relevant_endpoints_and_keeps_addresses(self):
        requests = []

        class Fixture(BaseHTTPRequestHandler):
            def do_GET(self):
                requests.append(self.path)
                body = {
                    "/direct": b"IP: 192.0.2.30",
                    "/proxy": b'{"ip":"2001:db8::38","city":"private-fixture"}',
                    "/invalid": b'{"ip":"private-fixture 999.999.999.999"}',
                }[self.path]
                self.send_response(200)
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)

            def log_message(self, *args):
                pass

        with ThreadingHTTPServer(("127.0.0.1", 0), Fixture) as server:
            worker = Thread(target=server.serve_forever, daemon=True)
            worker.start()
            try:
                states = run_ps("""
$Cfg = @{ externalProbes=$true; directIpUrl="$env:ORIGIN/direct"; proxyIpUrl="$env:ORIGIN/proxy";
          egressSeconds=30; gptSeconds=30 }
function Start-GptProbe { }
function Query([bool]$tun) {
    Reset-ExternalProbes
    for ($i=0;$i -lt 80;$i++) {
        $state = Get-ExternalState (Get-Date) $tun
        if ($state.Egress.Completed -or $state.Egress.Disabled) { return $state.Egress }
        Start-Sleep -Milliseconds 40
    }
    throw 'egress fixture timed out'
}
try {
    $direct = Query $false
    $both = Query $true
    $Cfg.directIpUrl = $Cfg.proxyIpUrl = "$env:ORIGIN/invalid"
    $invalid = Query $true
    $Cfg.externalProbes = $false
    $disabled = Query $true
    @($direct,$both,$invalid,$disabled) | ConvertTo-Json -Compress
} finally { Reset-ExternalProbes }
""", ORIGIN=f"http://127.0.0.1:{server.server_port}")
            finally:
                server.shutdown()
                worker.join()
        self.assertEqual(requests, ["/direct", "/direct", "/proxy", "/invalid", "/invalid"])
        self.assertEqual(states[0]["Direct"], "192.0.2.30")
        self.assertFalse(states[0]["Proxy"])
        self.assertEqual(states[1]["Proxy"], "2001:db8::38")
        self.assertNotIn("private-fixture", str(states))
        self.assertFalse(states[2]["Proxy"] or states[2]["Direct"])
        self.assertTrue(states[3]["Disabled"])
