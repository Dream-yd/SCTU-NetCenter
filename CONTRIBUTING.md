# 参与贡献

欢迎提交问题和修复。主程序支持便携运行。旧版迁移脚本、校园网参数和设备环境仍有各自的前提。

1. 提交问题前，请说明 Windows 版本、运行方式、复现步骤、期望行为和实际行为。
2. 测试校园认证时优先使用模拟门户和临时账号；未经授权不要对真实校园网络执行注销、反复认证或切换设备状态。
3. 不要在 Issue、截图、日志、提交或测试文件中包含校园网账号密码、令牌、真实认证参数、MAC 地址或个人网络信息。
4. 修改前阅读 README 中的依赖和固定路径说明；代码行为与文档应保持一致。
5. 对受影响的功能执行适当测试，并在提交说明中说明测试范围和未验证的设备/网络场景。

本项目的测试都在独立 Windows 虚拟机中进行。运行前核对虚拟机名称、磁盘和父盘链，关闭共享剪贴板，断开虚拟网卡，保持来宾桌面已解锁。测试时不要在该桌面同时操作。宿主机不运行测试或演示。

离线套件、解压验收、布局检查和便携包验收共用 `tests/Assert-VmDesktop.ps1`，只读取虚拟机型号、会话和当前输入桌面，检查失败时不会打开程序。该检查无法识别特定项目或确认宿主机的磁盘链。转移测试夹具时保留整个 `tests` 目录。

在 Windows 虚拟机内先用 `dotnet build app/NetCenter.csproj` 构建，再用 `python tests/run_offline.py` 跑隔离套件。对完整包使用 `--exe` 指定已发布的 NetCenter.exe，覆盖内置 Python 兼容测试。不要在未隔离的环境中直接运行迁移脚本。涉及界面时，使用 `dotnet run --project tests/DesktopChecks.csproj -- artifacts/preview` 生成模拟图，检查网络概览、账号、设置和连接记录四个页面。

只有完整便携包时，可在来宾桌面运行以下命令。它使用包内 Python，覆盖离线演示、设置、后台采样、连接状态切换、模拟账号、单实例、启动和焦点。此入口只接受 VMware、Hyper-V 或 VirtualBox 的 Windows 来宾机。它不能代替完整开发环境的回归套件。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Run-VmAcceptance.ps1 -ApplicationDirectory .\artifacts\release\app
```

有源码和离线依赖时，在来宾本地的可写目录解压源码和依赖。依赖目录下的 `dotnet` 放完整 .NET 8 x64 SDK，`nuget` 放项目所需的本地 nupkg，`runtime` 放与 `tools/Add-PythonRuntime.ps1` 校验值一致的 Python 压缩包和 pywin32 wheel。以下命令会构建便携版、渲染布局并运行便携包验收，结果保存在新的 `artifacts\guest-日期时间` 目录。完整离线套件仍需单独运行。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Build-InGuest.ps1 -Dependencies ..\dependencies
```

采集器每行输出一份 JSON，界面入口见 `app/NetworkSnapshot.cs`。变更字段时同步检查 `src/collector.ps1`、`app/DashboardViewModel.cs` 和测试数据。新增发行文件时显式列入项目文件或构建脚本，避免复制用户目录。
