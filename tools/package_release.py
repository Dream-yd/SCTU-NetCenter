"""Verify a fresh NetCenter build and produce a reproducible ZIP and SHA-256 file."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import zipfile

ROOT = Path(__file__).resolve().parents[1]
REQUIRED = (
    "app/NetCenter.exe", "app/NetCenter.dll", "app/Start-NetCenter.vbs", "app/Preview-NetCenter.vbs",
    "app/bluetooth/BluetoothAudioReceiver.exe", "app/bluetooth/LICENSE-BluetoothAudioReceiver.txt",
    "app/support/campus-auth/campus_auth.py", "app/support/hotspot/Keep-HotspotOn.ps1",
    "app/support/tools/clear-stale-cache.ps1", "app/backend/config.json",
    "app/backend/collector.ps1", "app/backend/network_link.ps1", "app/backend/windows_services.ps1",
    "app/backend/external_probes.ps1", "app/backend/backend.py", "app/backend/profile_lock.py",
    "app/backend/clear_hotspot_override.ps1", "app/backend/account_store.py",
    "app/backend/auth_bridge.py", "app/backend/auto_auth.py",
    "app/assets/icon-tray-ok.ico", "app/assets/icon-tray-idle.ico",
    "app/assets/icon-tray-err.ico", "app/assets/icon-tray-warn.ico",
    "docs/images/overview.png", "docs/images/profiles.png", "docs/images/settings.png", "docs/images/history.png", "docs/images/inspection.png",
    "docs/images/settings-dark.png", "docs/images/mini-pending.png",
    "docs/images/history-portal.png", "docs/images/history-scrolled.png",
    "docs/images/tray.png", "docs/images/tray-dark.png", "docs/images/tools.png",
    "docs/images/mini.png", "docs/images/dark.png", "docs/images/small.png",
    "docs/images/pending.png", "docs/images/disconnected.png", "docs/images/paused.png",
    "support/clash-guard/README.md", "README.md", "THIRD_PARTY_NOTICES.md",
)
RUNTIME = (
    "python.exe", "python314.dll", "python314.zip", "python314._pth", "win32crypt.pyd",
    "pywintypes314.dll", "LICENSE.txt", "LICENSE-pywin32.txt",
)
PRIVATE_NAMES = {
    "accounts.json", "default.json", "preferences.json", "state.json", "query_cache.txt",
    "last_state.txt", ".run.lock", ".profiles.lock", ".env",
}


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check_files(folder, embedded):
    for name in REQUIRED:
        path = folder / name
        if not path.is_file() or path.stat().st_size == 0:
            raise ValueError(f"Missing release component: {name}")
    if embedded:
        for name in RUNTIME:
            if not (folder / "app/runtime" / name).is_file():
                raise ValueError(f"Missing embedded dependency: {name}")
    for prefix in ("support", "app/support"):
        campus = json.loads((folder / prefix / "campus-auth/config.example.json").read_text(encoding="utf-8-sig"))
        hotspot = json.loads((folder / prefix / "hotspot/config.example.json").read_text(encoding="utf-8-sig"))
        if campus.get("user_id") != "" or campus.get("password") != "" or hotspot.get("Enabled") is not False:
            raise ValueError("Templates must be credential-free with the hotspot policy disabled")
    files = {}
    for path in sorted(folder.rglob("*")):
        if path.is_symlink():
            raise ValueError("Links are not allowed in a release")
        if not path.is_file():
            continue
        name = path.relative_to(folder).as_posix()
        if (path.name.lower() in PRIVATE_NAMES or path.suffix.lower() in {".bak", ".pdb", ".pyc", ".tmp"}
                or ".log" in path.name.lower() and path.suffix.lower() != ".dll"
                or path.name.lower() == "config.json" and name != "app/backend/config.json"
                or set(path.parts) & {"logs", "__pycache__", "_backup"}):
            raise ValueError("Unexpected local state or debug file in release")
        source = None
        if name.startswith("app/backend/"):
            source = ROOT / "src" / path.name
        elif name.startswith(("app/support/", "app/assets/")):
            source = ROOT / name[4:]
        elif name.startswith(("support/", "docs/images/", "assets/", "tools/")) or "/" not in name:
            source = ROOT / name
        if source and (not source.is_file() or digest(path) != digest(source)):
            raise ValueError(f"Stale or unknown source file: {name}")
        files[name] = path
    return files


def package(folder, embedded=True):
    folder = folder.resolve(strict=True)
    archive = folder.parent / (folder.name + ".zip")
    checksum = archive.with_suffix(".zip.sha256")
    if archive.exists() or checksum.exists():
        raise FileExistsError("Choose a new destination. Existing packages are preserved.")
    files = check_files(folder, embedded)
    with zipfile.ZipFile(archive, "x", compression=zipfile.ZIP_DEFLATED) as output:
        for name, path in files.items():
            entry = zipfile.ZipInfo(f"{folder.name}/{name}", date_time=(2026, 1, 1, 0, 0, 0))
            entry.compress_type = zipfile.ZIP_DEFLATED
            with output.open(entry, "w") as destination, path.open("rb") as source:
                shutil.copyfileobj(source, destination, 1024 * 1024)
    with zipfile.ZipFile(archive) as result:
        if result.testzip() or len(result.namelist()) != len(files):
            raise ValueError("ZIP verification failed")
    sha256 = digest(archive)
    with checksum.open("x", encoding="ascii") as output:
        output.write(f"{sha256}  {archive.name}\n")
    print(f"{len(files)} files, {archive.stat().st_size} bytes, CRC OK, SHA-256 {sha256}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--external-python", action="store_true")
    args = parser.parse_args()
    package(args.folder, not args.external_python)
