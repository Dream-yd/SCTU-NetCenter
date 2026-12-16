# Third-party notices

## BluetoothAudioReceiver

The bundled Bluetooth audio receiver is based on [Noxy229/BluetoothAudioReceiver](https://github.com/Noxy229/BluetoothAudioReceiver), including modifications from [Dream-yd/BluetoothAudioReceiver](https://github.com/Dream-yd/BluetoothAudioReceiver), local revision `cd9c868`. Copyright (c) 2026 Noxy. It is distributed under the MIT License; the complete copyright and license are in [vendor/BluetoothAudioReceiver/LICENSE](vendor/BluetoothAudioReceiver/LICENSE) and are included beside the packaged receiver.

## Dependencies

- [CommunityToolkit.Mvvm 8.2.2](https://github.com/CommunityToolkit/dotnet) — MIT, copyright .NET Foundation and contributors. See [license](third-party-licenses/CommunityToolkit.Mvvm-LICENSE.md) and [third-party notices](third-party-licenses/CommunityToolkit.Mvvm-ThirdPartyNotices.txt).
- [NAudio 2.2.1](https://github.com/naudio/NAudio) and associated NAudio components — MIT, copyright Mark Heath and contributors. See [license](third-party-licenses/NAudio-LICENSE.txt).
- Microsoft .NET and supporting runtime components are included in the self-contained Windows build and subject to their applicable licenses; see [.NET licensing](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT).

## Optional bundled Python runtime

The Windows x64 build made with `-BundlePython` contains [CPython 3.14.11 embedded distribution](https://www.python.org/downloads/release/python-31411/) and the win32crypt and pywintypes binaries from [pywin32 312](https://pypi.org/project/pywin32/312/). The distribution includes the original notices at `app/runtime/LICENSE.txt` and `app/runtime/LICENSE-pywin32.txt`. The package uses an isolated Python search path. See `tools/Add-PythonRuntime.ps1` in the source tree for provenance and SHA-256 checksums.
