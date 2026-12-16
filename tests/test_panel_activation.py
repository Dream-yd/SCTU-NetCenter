"""Exercise the real WPF window with synthetic WM_ACTIVATE notifications in isolation."""
import ctypes
import os
from pathlib import Path
import subprocess
import tempfile
import time
import unittest

ROOT = Path(__file__).resolve().parents[1]
USER = ctypes.windll.user32


def visible_panel(process_id):
    found = []

    @ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)
    def visit(hwnd, _):
        pid = ctypes.c_ulong()
        handle = ctypes.c_void_p(hwnd)
        USER.GetWindowThreadProcessId(handle, ctypes.byref(pid))
        if pid.value == process_id and USER.IsWindowVisible(handle):
            text = ctypes.create_unicode_buffer(100)
            USER.GetWindowTextW(handle, text, 100)
            if text.value == "NetCenter 网络中心":
                found.append(handle)
        return True

    USER.EnumWindows(visit, 0)
    return found[0] if found else None


class PanelActivationTests(unittest.TestCase):
    def test_pinned_panel_stays_and_unpinned_panel_hides_after_deactivation(self):
        exe = os.environ.get("NETCENTER_TEST_EXE", str(ROOT / "app/bin/Debug/net8.0-windows/NetCenter.exe"))
        for pinned in (True, False):
            with self.subTest(pinned=pinned), tempfile.TemporaryDirectory() as tmp:
                env = dict(os.environ, NETCENTER_OFFLINE="1", NETCENTER_DATA_DIR=tmp,
                           NETCENTER_INSTANCE_KEY=f"activation-{os.getpid()}-{pinned}")
                app = subprocess.Popen([exe] + (["--pin"] if pinned else []), env=env)
                try:
                    for _ in range(60):
                        handle = visible_panel(app.pid)
                        if handle:
                            break
                        time.sleep(0.1)
                    self.assertIsNotNone(handle)
                    time.sleep(0.9)
                    # Only send to a freshly resolved window belonging to this isolated test.
                    handle = visible_panel(app.pid)
                    self.assertIsNotNone(handle, "Panel lost focus before the test notification")
                    for active in (1, 0):
                        self.assertTrue(USER.SendMessageTimeoutW(handle, 6, active, 0, 2, 2000, None))
                    time.sleep(0.6)
                    self.assertEqual(bool(visible_panel(app.pid)), pinned)
                    self.assertIsNone(app.poll())
                finally:
                    if app.poll() is None:
                        subprocess.run(["taskkill", "/PID", str(app.pid), "/T", "/F"], capture_output=True)
                        app.wait(timeout=10)
