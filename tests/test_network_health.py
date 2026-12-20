"""Test production status aggregation with fabricated link, service and portal states."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]


class NetworkHealthTests(unittest.TestCase):
    def test_off_campus_optional_components_and_campus_protection(self):
        command = """
$ErrorActionPreference='Stop'
$tokens=$null
$errors=$null
$tree=[Management.Automation.Language.Parser]::ParseFile($env:NETCENTER_SCRIPT,[ref]$tokens,[ref]$errors)
if ($errors.Count) { throw $errors[0] }
$node=$tree.Find({ param($a) $a -is [Management.Automation.Language.FunctionDefinitionAst] -and $a.Name -eq 'Get-OverallState' },$true)
. ([scriptblock]::Create($node.Extent.Text))
$link=@{EthUp=$true; EthIp='192.0.2.1'; CampusIps=@()}
$portal=@{Code='offcampus';Severity='idle'}
$session=@{State=''}
$hotspot=@{State='Off';Desired='';Manual=''}
$clash=@{Core=$false;CampusGuard='Unavailable'}
function Health { Get-OverallState $link $portal $session $hotspot $clash }
$results=@{}
$results.home=Health
$link.EthIp=''
$results.waiting=Health
$link.EthUp=$false
$results.offline=Health
$link.EthUp=$true
$link.EthIp='192.0.2.1'
$link.CampusIps=@($link.EthIp)
$portal.Code='authorized';$portal.Severity='ok'
$results.missing=Health
$clash.Core=$true;$clash.CampusGuard='Pending'
$results.pending=Health
$clash.CampusGuard='OffCampus'
$results.unconfirmed=Health
$clash.CampusGuard='Locked'
$results.unknownTun=Health
$clash.Tun=$true
$results.tunConflict=Health
$clash.Tun=$false
$results.ready=Health
$link.CampusIps=@()
$results.staleLock=Health
$link.CampusIps=@($link.EthIp)
$hotspot.Desired='On'
$results.policy=Health
$hotspot.Manual='off'
$results.override=Health
$portal.Code='walled';$portal.Severity='warn'
$results.walled=Health
$session.State='action'
$results.failed=Health
$results | ConvertTo-Json -Compress
"""
        result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", command],
                                env=dict(os.environ, NETCENTER_SCRIPT=str(ROOT / "src/collector.ps1")),
                                capture_output=True, timeout=12, check=True)
        self.assertEqual(json.loads(result.stdout), {
            "home": "ok", "waiting": "warn", "offline": "err", "missing": "warn", "pending": "warn",
            "unconfirmed": "warn", "unknownTun": "warn", "tunConflict": "warn", "staleLock": "warn",
            "ready": "ok", "policy": "warn", "override": "ok", "walled": "warn", "failed": "err",
        })

    def test_guard_cancels_external_workers_and_keeps_portal_checks(self):
        command = """
$ErrorActionPreference='Stop'
. (Join-Path $env:SOURCE 'external_probes.ps1')
$tokens=$errors=$null
$tree=[Management.Automation.Language.Parser]::ParseFile((Join-Path $env:SOURCE 'collector.ps1'),[ref]$tokens,[ref]$errors)
if ($errors.Count) { throw $errors[0] }
foreach ($name in 'Get-AllState','Get-OverallState','Get-PortalState') {
    $node=$tree.Find({ param($a) $a -is [Management.Automation.Language.FunctionDefinitionAst] -and $a.Name -eq $name },$true)
    . ([scriptblock]::Create($node.Extent.Text))
}
$Cfg=@{externalProbes=$true; linkSeconds=0; probeSeconds=600; gptSeconds=60; egressSeconds=60}
$script:fixture=@{EthUp=$true; EthIp='192.0.2.9'; CampusIps=@(); Sig='outside'}
$script:guardEvent='OffCampus'
$script:portalCalls=$script:gptCalls=$script:egressCalls=0
function Get-LinkState { $script:fixture }
function Get-QuickSig { 'fixture' }
function Get-CampusSession { @{State=''} }
function Get-HotspotState { [pscustomobject]@{State='Off';Manual=''} }
function Get-HotspotDesired { '' }
function Get-ClashState { [pscustomobject]@{Core=$true; Tun=$true; CampusGuard='Unavailable'} }
function Get-ClashGuardState { $script:guardEvent }
function Get-SpeedSample { @{} }
function Test-TcpTimed { @{Ok=$true;Ms=1} }
function Get-Probe { $script:portalCalls++; @{Reachable=$true;Code=200} }
function Start-GptProbe { $script:gptCalls++ }
function Start-EgressProbe { $script:egressCalls++ }
function FakeWorker {
    $worker=[pscustomobject]@{Stopped=$false;Disposed=$false}
    $worker | Add-Member ScriptMethod Stop { $this.Stopped=$true }
    $worker | Add-Member ScriptMethod Dispose { $this.Disposed=$true }
    $worker
}
$outside=Get-AllState
$gpt=$script:GptPs=FakeWorker
$egress=$script:EgPs=FakeWorker
$script:GptResult=$script:EgResult=@{At=Get-Date;Proxy='old';Ok=$true}
$script:guardEvent='Pending'
$pending=Get-AllState
$cleared=($gpt.Stopped -and $gpt.Disposed -and $egress.Stopped -and $egress.Disposed -and
          -not $script:GptResult -and -not $script:EgResult -and -not $script:GptPs -and -not $script:EgPs)
$script:guardEvent='Locked'
$locked=Get-AllState
$script:guardEvent='OffCampus'
$script:fixture.Sig='campus'
$script:fixture.CampusIps=@($script:fixture.EthIp)
$campus=Get-AllState
$script:fixture.Sig='outside'
$script:fixture.CampusIps=@()
$resumed=Get-AllState
@{cleared=$cleared; calls=@($script:gptCalls,$script:egressCalls,$script:portalCalls);
  paused=@($pending.Egress.CampusPaused,$locked.Egress.CampusPaused,$campus.Egress.CampusPaused);
  resumed=(-not $resumed.Egress.Disabled -and -not $resumed.Egress.Proxy);
  portal=$campus.Portal.Code} | ConvertTo-Json -Compress
"""
        result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy",
                                 "Bypass", "-Command", command], env=dict(os.environ, SOURCE=str(ROOT / "src")),
                                capture_output=True, timeout=12, check=True)
        self.assertEqual(json.loads(result.stdout), {
            "cleared": True, "calls": [2, 2, 1], "paused": [True, True, True],
            "resumed": True, "portal": "authorized",
        })

    def test_clash_guard_event_lifecycle(self):
        command = r"""
$ErrorActionPreference='Stop'
$tokens=$errors=$null
$tree=[Management.Automation.Language.Parser]::ParseFile($env:NETCENTER_SCRIPT,[ref]$tokens,[ref]$errors)
if ($errors.Count) { throw $errors[0] }
$node=$tree.Find({ param($a) $a -is [Management.Automation.Language.FunctionDefinitionAst] -and
    $a.Name -eq 'Get-ClashGuardState' },$true)
$original='Local\NetCenter.ClashGuard'
if (-not $node -or -not $node.Extent.Text.Contains($original)) { throw 'Cannot isolate guard events' }
$prefix='Local\NetCenter-Test-'+[guid]::NewGuid()
. ([scriptblock]::Create($node.Extent.Text.Replace($original,$prefix)))
$events=@{}
$states=@{missing=Get-ClashGuardState}
try {
    foreach ($name in 'Ready','Pending','Campus') {
        $events[$name]=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,"$prefix.$name")
    }
    $states.starting=Get-ClashGuardState
    $null=$events.Ready.Set()
    $states.ready=Get-ClashGuardState
    $null=$events.Campus.Set()
    $states.campus=Get-ClashGuardState
    $null=$events.Pending.Set()
    $states.both=Get-ClashGuardState
    $null=$events.Campus.Reset()
    $states.pending=Get-ClashGuardState
    $null=$events.Pending.Reset()
    $states.cleared=Get-ClashGuardState
} finally {
    foreach ($eventHandle in $events.Values) { $eventHandle.Dispose() }
}
$states.closed=Get-ClashGuardState
$states | ConvertTo-Json -Compress
"""
        result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", command],
                                env=dict(os.environ, NETCENTER_SCRIPT=str(ROOT / "src/windows_services.ps1")),
                                capture_output=True, timeout=12)
        self.assertEqual(result.returncode, 0, result.stderr.decode(errors="replace"))
        self.assertEqual(json.loads(result.stdout), {
            "missing": "Unavailable", "starting": "Pending", "ready": "OffCampus", "campus": "Locked",
            "both": "Pending", "pending": "Pending", "cleared": "OffCampus", "closed": "Unavailable",
        })

    def test_complete_collector_without_network_or_device_access(self):
        # Keep the real scheduler, JSON writer and service caches. Provide mock devices.
        with tempfile.TemporaryDirectory(prefix="NetCenter collector ") as tmp:
            root = Path(tmp)
            shutil.copy(ROOT / "src/collector.ps1", root)
            cfg = json.loads((ROOT / "src/config.json").read_text(encoding="utf-8"))
            cfg["externalProbes"] = False
            (root / "config.json").write_text(json.dumps(cfg), encoding="utf-8")
            (root / "network_link.ps1").write_text("""
function Get-LinkState {
    [pscustomobject]@{ EthUp=$true; EthIp='192.0.2.1'; WifiUp=$false; Sig='fixture'; CampusIps=@() }
}
function Get-SpeedSample { [pscustomobject]@{Rx=100;Tx=10} }
function Test-TcpTimed { throw 'Unexpected portal request' }
""", encoding="utf-8-sig")
            (root / "windows_services.ps1").write_text("""
function Get-QuickSig { 'test' }
function Get-CampusSession { [pscustomobject]@{State=''} }
function Get-HotspotState { [pscustomobject]@{State='Off';Manual=''} }
function Get-HotspotDesired { 'Off' }
function Get-ClashState { [pscustomobject]@{Core=$false;Tun=$false;CampusGuard='Unavailable'} }
function Get-ClashGuardState { 'Unavailable' }
""", encoding="utf-8-sig")
            shutil.copy(ROOT / "src/external_probes.ps1", root)
            env = dict(os.environ, NETCENTER_OFFLINE="0", NETCENTER_DATA_DIR=tmp, NETCENTER_REFRESH_SECONDS="5")
            result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy",
                                     "Bypass", "-File", str(root / "collector.ps1"), "-Once"],
                                    capture_output=True, timeout=12, env=env)
            self.assertEqual(result.returncode, 0, result.stderr.decode(errors="replace"))
            state = json.loads(result.stdout)
            self.assertEqual(state["Portal"]["Code"], "offcampus")
            self.assertEqual(state["Overall"], "ok")
            self.assertEqual(state["RefreshSeconds"], 5)
            self.assertEqual(state["Hotspot"]["Desired"], "Off")
            self.assertTrue(state["Egress"]["Disabled"])
