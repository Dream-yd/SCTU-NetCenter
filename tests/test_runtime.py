"""Offline checks for the WPF client, process boundaries and portable distribution."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
EXE = Path(os.environ.get("NETCENTER_TEST_EXE", ROOT / "app/bin/Debug/net8.0-windows/NetCenter.exe"))
PS = ["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File"]


class RuntimeTests(unittest.TestCase):
    def test_desktop_state_transitions_and_layout(self):
        process = subprocess.run(["dotnet", "run", "--project", str(ROOT / "tests/DesktopChecks.csproj")],
                                 capture_output=True, timeout=90)
        self.assertEqual(process.returncode, 0, process.stderr.decode(errors="replace"))
        self.assertIn(b"Desktop checks passed", process.stdout)

    def test_policy_is_inert_when_missing_malformed_or_disabled(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            script = ROOT / "support/hotspot/Keep-HotspotOn.ps1"
            env = dict(os.environ, NETCENTER_HOTSPOT_DIR=tmp)
            for value in [None, "{", "{}", '{"Enabled":"false"}', '{"Enabled":false}']:
                with self.subTest(value=value):
                    if value:
                        (root / "config.json").write_text(value, encoding="utf-8")
                    result = subprocess.run([*PS, str(script)], env=env, capture_output=True, timeout=10)
                    self.assertEqual(result.returncode, 0)
                    self.assertFalse((root / "state.json").exists())
                    self.assertFalse((root / "logs").exists())

    def test_unsupported_collector_intervals_are_rejected_before_sampling(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            script = shutil.copy(ROOT / "src/collector.ps1", root)
            cfg = json.loads((ROOT / "src/config.json").read_text(encoding="utf-8"))
            cfg["refreshSeconds"] = 0
            (root / "config.json").write_text(json.dumps(cfg), encoding="utf-8")
            result = subprocess.run([*PS, script, "-Once", "-Offline"], capture_output=True, timeout=10)
            self.assertNotEqual(result.returncode, 0)
            self.assertNotIn(b'"Link"', result.stdout)

    def test_session_snapshot_excludes_private_metadata(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "last_state.txt").write_text("action", encoding="utf-8")
            (root / "config.json").write_text('{"user_id":"private-fixture"}', encoding="utf-8")
            (root / "campus_auth.log").write_text("[fixture] private-fixture", encoding="utf-8")
            (root / "query_cache.txt").write_text("wlanuserip=192.0.2.1&token=private-fixture", encoding="utf-8")
            command = """
$ErrorActionPreference='Stop'
. (Join-Path $env:NETCENTER_SOURCE 'windows_services.ps1')
$Cfg=@{campusDir=$env:NETCENTER_CAMPUS_DIR}
Get-CampusSession | ConvertTo-Json -Compress
"""
            env = dict(os.environ, NETCENTER_SOURCE=str(ROOT / "src"), NETCENTER_CAMPUS_DIR=tmp)
            result = subprocess.run([*PS[:-1], "-Command", command], env=env, capture_output=True, timeout=10)
            self.assertEqual(result.returncode, 0)
            self.assertEqual(json.loads(result.stdout), {"State": "action", "SessionIp": "192.0.2.1"})

    @unittest.skipUnless((EXE.parent / "runtime/python.exe").is_file(), "Requires -BundlePython")
    def test_portable_runtime_shares_the_existing_dpapi_format(self):
        with tempfile.TemporaryDirectory(prefix="NetCenter 中文 ") as tmp:
            root = Path(tmp)
            data = root / "data"
            campus = root / "campus"
            campus.mkdir()
            (campus / "config.json").write_text("{}", encoding="utf-8")
            (campus / "campus_auth.py").write_text("""
def acquire_lock(): return True
def release_lock(): pass
def load_config(path): return {}
def once(cfg):
    assert cfg['user_id'] == 'demo' and cfg['password'] == '模拟密码'
    return 0, '模拟验证完成'
""", encoding="utf-8")
            env = dict(os.environ, NETCENTER_DATA_DIR=str(data), NETCENTER_CAMPUS_DIR=str(campus))
            embedded = EXE.parent / "runtime/python.exe"
            script = EXE.parent / "backend/backend.py"

            def call(interpreter, **body):
                process = subprocess.run([str(interpreter), "-B", "-X", "utf8", str(script)], env=env,
                                         input=json.dumps(body, ensure_ascii=False), encoding="utf-8",
                                         cwd=root, capture_output=True, check=True, timeout=12)
                self.assertNotIn("模拟密码", process.stdout + process.stderr)
                response = json.loads(process.stdout)
                self.assertTrue(response["ok"])
                return response

            for writer, reader in [(sys.executable, embedded), (embedded, sys.executable)]:
                result = call(writer, action="save", name="临时", username="demo", password="模拟密码",
                              includeProfiles=True)
                self.assertEqual(result["accounts"], [{"name": "临时", "username": "demo"}])
                self.assertEqual(call(reader, action="auth", name="临时")["message"], "模拟验证完成")
                self.assertNotIn("模拟密码", (data / "accounts.json").read_text(encoding="utf-8"))
            self.assertEqual((campus / "config.json").read_text(encoding="utf-8"), "{}")
