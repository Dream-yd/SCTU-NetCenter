import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]


class SettingsUiTests(unittest.TestCase):
    def test_new_install_and_persistent_preferences(self):
        exe = os.environ.get("NETCENTER_TEST_EXE", str(ROOT / "app/bin/Debug/net8.0-windows/NetCenter.exe"))
        with tempfile.TemporaryDirectory(prefix="NetCenter 模拟目录 ") as tmp:
            root = Path(tmp)
            env = dict(os.environ, NETCENTER_TEST_EXE=exe, NETCENTER_DATA_DIR=tmp,
                       NETCENTER_INSTANCE_KEY=f"settings-{os.getpid()}", NETCENTER_OFFLINE="1")
            for key in ("NETCENTER_CAMPUS_DIR", "NETCENTER_HOTSPOT_DIR", "NETCENTER_REFRESH_SECONDS"):
                env.pop(key, None)
            result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                                     "-File", str(ROOT / "tests/verify_settings.ps1")],
                                    capture_output=True, timeout=50, env=env)
            self.assertEqual(result.returncode, 0, result.stderr.decode("utf-8", errors="replace"))
            self.assertFalse(json.loads((root / "hotspot/config.json").read_text(encoding="utf-8-sig"))["Enabled"])
            campus = json.loads((root / "campus/config.json").read_text(encoding="utf-8-sig"))
            self.assertFalse(campus["user_id"] or campus["password"])
            self.assertFalse((root / "accounts.json").exists())
            saved = json.loads((root / "preferences.json").read_text(encoding="utf-8"))
            self.assertFalse(saved["HideAddresses"])
            self.assertTrue(saved["PauseExternalProbes"])
            self.assertTrue(saved["FollowSystem"])
            self.assertEqual(saved["RefreshSeconds"], 2)

    def test_incomplete_preferences_protect_reopened_dashboard(self):
        exe = os.environ.get("NETCENTER_TEST_EXE", str(ROOT / "app/bin/Debug/net8.0-windows/NetCenter.exe"))
        with tempfile.TemporaryDirectory(prefix="NetCenter privacy ") as tmp:
            profile = Path(tmp) / "preferences.json"
            original = '{"RefreshSeconds":5}'
            profile.write_text(original, encoding="utf-8")
            env = {key: value for key, value in os.environ.items() if not key.startswith("NETCENTER_")}
            env.update(NETCENTER_TEST_EXE=exe, NETCENTER_DATA_DIR=tmp,
                       NETCENTER_INSTANCE_KEY=f"privacy-{os.getpid()}", NETCENTER_OFFLINE="1")
            result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                                     "-File", str(ROOT / "tests/verify_privacy.ps1")],
                                    capture_output=True, timeout=90, env=env)
            self.assertEqual(result.returncode, 0, result.stderr.decode("utf-8", errors="replace"))
            self.assertEqual(profile.read_text(encoding="utf-8"), original)
            self.assertFalse((Path(tmp) / "accounts.json").exists())
