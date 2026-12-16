import os
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]


class DemoTests(unittest.TestCase):
    def test_demo_is_independent_and_never_creates_a_profile(self):
        exe = os.environ.get("NETCENTER_TEST_EXE", str(ROOT / "app/bin/Debug/net8.0-windows/NetCenter.exe"))
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            env = dict(os.environ, NETCENTER_TEST_EXE=exe, NETCENTER_INSTANCE_KEY=f"demo-{os.getpid()}",
                       NETCENTER_DATA_DIR=str(root / "profile"), NETCENTER_CAMPUS_DIR=str(root / "campus"),
                       NETCENTER_HOTSPOT_DIR=str(root / "hotspot"), NETCENTER_PYTHON=str(root / "missing.exe"))
            result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy",
                                     "Bypass", "-File", str(ROOT / "tests/verify_demo.ps1")],
                                    capture_output=True, timeout=45, env=env)
            self.assertEqual(result.returncode, 0, result.stderr.decode(errors="replace"))
            self.assertEqual(list(root.iterdir()), [])
