import ctypes
import os
import subprocess
import tempfile
import time
import unittest
from pathlib import Path

class SingleInstanceTests(unittest.TestCase):
    def test_second_instance_exits_without_starting_another_tray(self):
        exe=Path(os.environ.get('NETCENTER_TEST_EXE') or Path(__file__).resolve().parents[1]/'app/bin/Debug/net8.0-windows/NetCenter.exe')
        with tempfile.TemporaryDirectory() as data:
            env=dict(os.environ, NETCENTER_DATA_DIR=data, NETCENTER_INSTANCE_KEY='test-'+str(os.getpid()))
            first=subprocess.Popen([str(exe)],env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
            second=None
            try:
                time.sleep(2)
                self.assertIsNone(first.poll(),'first instance exited unexpectedly')
                second=subprocess.Popen([str(exe)],env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
                try: second.wait(timeout=5)
                except subprocess.TimeoutExpired: self.fail('second instance remained running')
                self.assertEqual(second.returncode,0)
            finally:
                for p in (second,first):
                    if p and p.poll() is None:
                        subprocess.run(['taskkill','/PID',str(p.pid),'/T','/F'],capture_output=True)
                        p.wait(timeout=10)

    def test_manual_relaunch_opens_hidden_instance_but_background_does_not(self):
        exe = Path(os.environ.get("NETCENTER_TEST_EXE") or Path(__file__).resolve().parents[1] / "app/bin/Debug/net8.0-windows/NetCenter.exe")
        with tempfile.TemporaryDirectory() as tmp:
            env = dict(os.environ, NETCENTER_DATA_DIR=tmp, NETCENTER_OFFLINE="1",
                       NETCENTER_INSTANCE_KEY=f"reopen-{os.getpid()}")
            app = subprocess.Popen([str(exe), "--background", "--pin"], env=env)

            def is_visible():
                found = []
                user32 = ctypes.windll.user32

                @ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)
                def visit(hwnd, _):
                    pid = ctypes.c_ulong()
                    user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
                    if pid.value == app.pid and user32.IsWindowVisible(hwnd):
                        found.append(True)
                    return True
                user32.EnumWindows(visit, 0)
                return bool(found)

            try:
                time.sleep(2)
                subprocess.run([str(exe), "--background"], env=env, check=True, timeout=8)
                time.sleep(0.5)
                self.assertFalse(is_visible())
                subprocess.run([str(exe)], env=env, check=True, timeout=8)
                for _ in range(40):
                    if is_visible():
                        break
                    time.sleep(0.1)
                self.assertTrue(is_visible(), "A manual launch did not show the running panel")
                self.assertIsNone(app.poll())
            finally:
                if app.poll() is None:
                    subprocess.run(["taskkill", "/PID", str(app.pid), "/T", "/F"], capture_output=True)
                    app.wait(timeout=10)
