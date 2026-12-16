"""Run the repeatable Windows checks without portal traffic or machine-specific tasks."""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--exe", type=Path, default=ROOT / "app/bin/Debug/net8.0-windows/NetCenter.exe")
    parser.add_argument("--interactive-focus", action="store_true", help="Also require real foreground activation.")
    options = parser.parse_args()
    subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                    "-File", str(ROOT / "tests/Assert-VmDesktop.ps1")], check=True, timeout=30)
    exe = options.exe.resolve(strict=True)
    if exe.name.lower() != "netcenter.exe" or not (exe.parent / "backend/collector.ps1").is_file():
        parser.error("Please build NetCenter first and pass its executable.")
    for key in list(os.environ):
        if key.startswith("NETCENTER_"):
            del os.environ[key]
    os.environ.update(NETCENTER_OFFLINE="1", NETCENTER_TEST_EXE=str(exe), PYTHONUTF8="1")
    (ROOT / "artifacts").mkdir(exist_ok=True)
    excluded = {"test_migration"}  # Reads real, machine-specific scheduled tasks.
    if not options.interactive_focus:
        excluded.add("test_focus")
    names = sorted(p.stem for p in (ROOT / "tests").glob("test_*.py") if p.stem not in excluded)
    print("Offline checks. Separate tests:", ", ".join(sorted(excluded)), flush=True)
    suite = unittest.defaultTestLoader.loadTestsFromNames(names)
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    return 0 if result.wasSuccessful() else 1


if __name__ == "__main__":
    sys.exit(main())
