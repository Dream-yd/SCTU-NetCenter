"""Verify and smoke-test the unpacked Windows bundle in an isolated Unicode path."""
import argparse
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]


def verify(archive):
    subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                    "-File", str(ROOT / "tests/Assert-VmDesktop.ps1")], check=True, timeout=30)
    archive = archive.resolve(strict=True)
    expected = archive.with_suffix(".zip.sha256").read_text(encoding="ascii").split(maxsplit=1)[0]
    with archive.open("rb") as source:
        if hashlib.file_digest(source, "sha256").hexdigest() != expected:
            raise ValueError("Archive hash mismatch")
    with tempfile.TemporaryDirectory(prefix="网络中心 解压验收 ") as tmp:
        folder = Path(tmp)
        with zipfile.ZipFile(archive) as package:
            for item in package.infolist():
                if not (folder / item.filename).resolve().is_relative_to(folder):
                    raise ValueError("Unexpected extraction path")
            package.extractall(folder)
        app = folder / archive.stem / "app"
        exe = app / "NetCenter.exe"
        if not exe.is_file() or not (app / "runtime/python.exe").is_file():
            raise ValueError("Missing portable application")
        env = {key: value for key, value in os.environ.items() if not key.startswith("NETCENTER_")}
        env.update(NETCENTER_TEST_EXE=str(exe), NETCENTER_OFFLINE="1", PYTHONUTF8="1")
        # Do not allow accidental fallback to a system interpreter in the packaged app.
        env["PATH"] = os.pathsep.join(str(Path(os.environ["SystemRoot"]) / suffix) for suffix in
                                      ["System32", "System32/WindowsPowerShell/v1.0", "System32/wbem"])
        subprocess.run([sys.executable, "-m", "unittest", "-v",
                        "test_runtime.RuntimeTests.test_portable_runtime_shares_the_existing_dpapi_format",
                        "test_demo", "test_settings_ui", "test_accounts_ui.AccountUiTests.test_two_profiles_can_be_managed_without_touching_real_accounts"],
                       cwd=ROOT / "tests", env=env, check=True, timeout=210)
        if any(path.name in {"accounts.json", "preferences.json", "default.json", "__pycache__"}
               for path in app.rglob("*")):
            raise ValueError("App directory contains runtime state")
        print("Verified ZIP, bundled interpreter, demo, accounts and preferences in a Unicode path.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path, help="Locally built release, accompanied by .zip.sha256")
    verify(parser.parse_args().archive)
