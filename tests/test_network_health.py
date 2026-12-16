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
$clash.CampusGuard='Locked'
$results.ready=Health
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
            "ready": "ok", "policy": "warn", "override": "ok", "walled": "warn", "failed": "err",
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
