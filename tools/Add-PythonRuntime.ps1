#Requires -Version 5.1
# Build-only. Hashes are pinned to the official CPython release and PyPI wheel.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ApplicationDirectory,
    [Parameter(Mandatory)][string]$CacheDirectory
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-VerifiedDependency {
    param([string]$Url, [string]$Sha256)
    $path = Join-Path $CacheDirectory ([IO.Path]::GetFileName($Url))
    if (-not (Test-Path -LiteralPath $path)) {
        [IO.Directory]::CreateDirectory($CacheDirectory) | Out-Null
        $temp = Join-Path $CacheDirectory ([guid]::NewGuid().ToString('N') + '.tmp')
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $temp -TimeoutSec 120
            if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $Sha256) { throw '运行时下载校验失败。' }
            [IO.File]::Move($temp, $path)
        } finally {
            if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
        }
    }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $Sha256) {
        throw '缓存校验失败，请检查运行时缓存。'
    }
    return $path
}

$runtime = Join-Path $ApplicationDirectory 'runtime'
if (Test-Path -LiteralPath $runtime) { throw '运行时目录已存在，拒绝覆盖。' }
$python = Get-VerifiedDependency 'https://www.python.org/ftp/python/3.14.11/python-3.14.11-embed-amd64.zip' '52b9775fe08eb7344068fb2ea161482cd78fdccbbe921603271cd60aaaec5964'
$wheel = Get-VerifiedDependency 'https://files.pythonhosted.org/packages/21/82/3bf86d2e2808902013132e1ce905a7da0da53790f3836c64bf44d55e24f3/pywin32-312-cp314-cp314-win_amd64.whl' 'a4dd3a848290ef724347b19f301045831d8e802fa4464f491b98b1e0a081432e'
[IO.Compression.ZipFile]::ExtractToDirectory($python, $runtime)
$archive = [IO.Compression.ZipFile]::OpenRead($wheel)
try {
    $entries = @{
        'win32/win32crypt.pyd' = 'win32crypt.pyd'
        'pywin32_system32/pywintypes314.dll' = 'pywintypes314.dll'
        'win32/License.txt' = 'LICENSE-pywin32.txt'
    }
    foreach ($name in $entries.Keys) {
        $entry = $archive.GetEntry($name)
        if (-not $entry) { throw "依赖文件不完整：$name" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $runtime $entries[$name]))
    }
} finally { $archive.Dispose() }
# Keep the embedded interpreter isolated from PATH, user packages and the working directory.
[IO.File]::WriteAllLines((Join-Path $runtime 'python314._pth'), @('python314.zip', '.', '..\backend'), [Text.Encoding]::ASCII)
& (Join-Path $runtime 'python.exe') -B -X utf8 -c 'import win32crypt, backend, ssl; assert callable(backend.run)'
if ($LASTEXITCODE -ne 0) { throw '内置 Python 运行时自检失败。' }
Write-Output '已验证内置 Python 运行时及账号后端。'
