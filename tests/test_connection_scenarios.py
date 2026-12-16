"""Drive the real panel across controlled link changes and a collector restart."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
import uuid


ROOT = Path(__file__).resolve().parents[1]
COLLECTOR = r"""
param([int]$ParentPid,[long]$ParentStartTicks)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$owner=[Diagnostics.Process]::GetProcessById($ParentPid)
if ($owner.StartTime.ToUniversalTime().Ticks -ne $ParentStartTicks) { exit 3 }
while(-not $owner.HasExited) {
    try { $phase=[int]::Parse([IO.File]::ReadAllText((Join-Path $env:NETCENTER_DATA_DIR 'phase'))) } catch { Start-Sleep -Milliseconds 50; continue }
    if ($phase -eq 4) { exit 1 }
    $wired=$phase -le 1
    $wifi=$phase -eq 3
    $link=@{Sig=[string]$phase;Summary='private-fixture';EthUp=$wired;WifiUp=$wifi;CampusIps=@()}
    if ($phase -eq 1) { $link.EthIp='192.0.2.10'; $link.CampusIps=@('192.0.2.10') }
    if ($wifi) { $link.WifiIp='192.0.2.11' }
    $frame=@{
        Overall=@('warn','warn','err','ok')[$phase]; Link=$link
        Portal=@{Code=@('offcampus','walled','offcampus','offcampus')[$phase]; Text='fixture'; Ms=3; Severity='idle'}
        Speed=@{Rx=2048;Tx=1024;RxText='2 KB/s';TxText='1 KB/s'}
        Egress=@{Disabled=$true}
    }
    [Console]::WriteLine(($frame | ConvertTo-Json -Compress -Depth 5))
    [Console]::Out.Flush()
    Start-Sleep -Milliseconds 250
}
"""


class ConnectionScenarioTests(unittest.TestCase):
    def test_notices_mini_timer_privacy_and_collector_recovery(self):
        exe = Path(os.environ.get("NETCENTER_TEST_EXE", ROOT / "app/bin/Debug/net8.0-windows/NetCenter.exe"))
        with tempfile.TemporaryDirectory(prefix="网络中心 连接提示 ") as tmp:
            root = Path(tmp)
            app = root / "app"
            shutil.copytree(exe.parent, app)
            profile = root / "data"
            profile.mkdir()
            (profile / "preferences.json").write_text(
                '{"HideAddresses":true,"PauseExternalProbes":true}', encoding="utf-8")
            (app / "backend/collector.ps1").write_text(COLLECTOR, encoding="utf-8-sig")
            env = {key: val for key, val in os.environ.items() if not key.startswith("NETCENTER_")}
            env.update(NETCENTER_TEST_EXE=str(app / "NetCenter.exe"), NETCENTER_OFFLINE="1",
                       NETCENTER_INSTANCE_KEY="scenario-" + uuid.uuid4().hex, NETCENTER_DATA_DIR=str(profile))
            result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy",
                                     "Bypass", "-File", str(ROOT / "tests/verify_connection_scenarios.ps1")],
                                    capture_output=True, env=env, timeout=130)
            self.assertEqual(result.returncode, 0, result.stderr.decode("utf-8", errors="replace"))
            self.assertFalse((profile / "accounts.json").exists())
