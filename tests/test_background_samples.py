"""Check samples, history and privacy while the actual WPF tray is hidden."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
import uuid


ROOT = Path(__file__).resolve().parents[1]


class BackgroundSamplesTests(unittest.TestCase):
    def test_reopening_after_offline_transition_shows_latest_data_and_history(self):
        exe = Path(os.environ.get("NETCENTER_TEST_EXE", ROOT / "app/bin/Debug/net8.0-windows/NetCenter.exe"))
        with tempfile.TemporaryDirectory(prefix="NetCenter hidden ") as tmp:
            root = Path(tmp)
            app = root / "app"
            shutil.copytree(exe.parent, app)
            profile = root / "data"
            profile.mkdir()
            (profile / "preferences.json").write_text(
                '{"HideAddresses":true,"PauseExternalProbes":true,"RefreshSeconds":1}', encoding="utf-8")
            (app / "backend/collector.ps1").write_text("""
param([int]$ParentPid,[long]$ParentStartTicks)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$owner=[Diagnostics.Process]::GetProcessById($ParentPid)
if ($owner.StartTime.ToUniversalTime().Ticks -ne $ParentStartTicks) { exit 3 }
[IO.File]::WriteAllText((Join-Path $env:NETCENTER_DATA_DIR 'collector-started'),'ok')
for ($i=0; -not $owner.HasExited; $i++) {
    $online=$i -ge 1
    $link=@{Sig=[string]$online; Summary='private-fixture'; EthUp=$online; WifiUp=$false; CampusIps=@()}
    if ($online) { $link.EthIp='192.0.2.10' }
    $frame=@{
        Overall='ok'; Link=$link; Portal=@{Code='offcampus'; Text='test'; Ms=-1}
        Speed=@{Rx=2048;Tx=1024;RxText='2 KB/s';TxText='1 KB/s'}
        Egress=@{Disabled=$true}
    }
    if ($i -eq 2 -or $i -eq 3) {
        $frame.Speed.ReceivedBytes=1048576
        $frame.Speed.SentBytes=512
        $frame.Speed.MeasuredAt=[DateTimeOffset]::Now.ToString('o')
    }
    [Console]::WriteLine(($frame | ConvertTo-Json -Compress -Depth 5))
    [Console]::Out.Flush()
    if ($i -eq 3) { [IO.File]::WriteAllText((Join-Path $env:NETCENTER_DATA_DIR 'ready'),'ok') }
    Start-Sleep -Milliseconds 250
}
""", encoding="utf-8-sig")
            env = {key: val for key, val in os.environ.items() if not key.startswith("NETCENTER_")}
            env.update(NETCENTER_TEST_EXE=str(app / "NetCenter.exe"), NETCENTER_OFFLINE="1",
                       NETCENTER_INSTANCE_KEY="hidden-" + uuid.uuid4().hex, NETCENTER_DATA_DIR=str(profile))
            result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy",
                                     "Bypass", "-File", str(ROOT / "tests/verify_background_samples.ps1")],
                                    capture_output=True, env=env, timeout=90)
            self.assertEqual(result.returncode, 0, result.stderr.decode("utf-8", errors="replace"))
            self.assertFalse((profile / "accounts.json").exists())
