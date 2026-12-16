#Requires -Version 5.1
[CmdletBinding()]
param([string]$ApplicationDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'app'))
$ErrorActionPreference = 'Stop'

& (Join-Path $PSScriptRoot 'Assert-VmDesktop.ps1')
$directory = (Resolve-Path -LiteralPath $ApplicationDirectory).Path
$python = Join-Path $directory 'runtime\python.exe'
$exe = Join-Path $directory 'NetCenter.exe'
foreach ($file in @($exe, $python, (Join-Path $directory 'backend\collector.ps1'))) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw '请指定已解压完整便携包的 app 目录。' }
}

$program = @"
from pathlib import Path
import os, sys, unittest
tests = Path(sys.argv[1]).resolve()
exe = Path(sys.argv[2]).resolve()
sys.path.insert(0, str(tests))
for key in list(os.environ):
    if key.upper().startswith("NETCENTER_"):
        del os.environ[key]
os.environ.update(NETCENTER_OFFLINE="1", NETCENTER_TEST_EXE=str(exe), PYTHONUTF8="1")
names = ["test_demo", "test_settings_ui", "test_background_samples",
         "test_connection_scenarios", "test_accounts_ui", "test_single_instance",
         "test_startup", "test_panel_activation", "test_focus"]
suite = unittest.defaultTestLoader.loadTestsFromNames(names)
result = unittest.TextTestRunner(verbosity=2).run(suite)
sys.exit(0 if result.wasSuccessful() and not result.skipped else 1)
"@
# Pass code over stdin to avoid Windows quoting of multiline Python.
$program | & $python -B -X utf8 - $PSScriptRoot $exe
if ($LASTEXITCODE -ne 0) { throw '来宾验收未全部通过，请查看上方失败项。' }
