# SCTU-NetCenter 0.3.0 预览版 10

Windows 托盘里的网络面板。查看网速趋势、校园认证状态、移动热点和 Clash，管理四川旅游学院校园网账号。

[下载 Windows x64 便携版](https://github.com/Dream-yd/SCTU-NetCenter/releases/download/v0.3.0-preview.10/NetCenter-0.3.0-preview.10-win-x64.zip) · [离线图文指南](https://github.com/Dream-yd/SCTU-NetCenter/releases/download/v0.3.0-preview.10/NetCenter-0.3.0-preview.10-guide.html) · [更新说明与校验值](https://github.com/Dream-yd/SCTU-NetCenter/releases/tag/v0.3.0-preview.10)

**第一次打开**　下载文件名以 `win-x64.zip` 结尾的附件，完整解压到新文件夹，打开其中的 `app\NetCenter.exe`。GitHub 自动生成的 Source code 压缩包只含源码。Windows x64 完整包内置 .NET、Python、账号加密依赖和蓝牙接收器，无需安装开发工具或准备 E 盘。建议使用 Windows 10 2004 及以上或 Windows 11，保留系统自带的 Windows PowerShell 5.1。

**从旧版升级**　先从托盘退出旧版，解压新版到独立目录，保留原账号库和旧配置。新版沿用当前 Windows 用户的账号。若已设置自启，请将原入口改到新版的 `app\Start-NetCenter.vbs`，避免两个版本争用同一个托盘实例。

**登录时启动**　没有旧自启项时，可按 Win+R，输入 `shell:startup`，将 `app\Start-NetCenter.vbs` 的快捷方式放入打开的文件夹。下次登录后面板会静默驻留托盘。移除该快捷方式即可取消。移动程序目录后需同步更新快捷方式。

| 网络概览 | 校园网账号 | 偏好与诊断 |
|:--:|:--:|:--:|
| ![网速趋势和网络状态](docs/images/overview.png) | ![账号管理](docs/images/profiles.png) | ![显示和诊断设置](docs/images/settings.png) |

[深色外观](docs/images/dark.png) · [小屏布局](docs/images/small.png) · [查看网速曲线读数](docs/images/inspection.png) · [查看连接记录示例](docs/images/history.png)

预览图由实际 WPF 控件离线渲染，全部地址、账号、状态和速度曲线均为示例。

## 可先体验离线演示

双击 `app\Preview-NetCenter.vbs`，或运行 `app\NetCenter.exe --demo`。演示可与正式托盘并存，使用内存中的模拟数据，不启动采集器或认证后端，不读取和修改用户账号。可以切换页面、隐藏地址、调整刷新间隔。点右下角“切换场景”，可依次体验校园网待认证、断开、校外 Wi-Fi 和校园网恢复。按 Esc 或点右上角 × 结束演示，偏好不会写入磁盘。

## 第一次使用

1. 再次双击 `NetCenter.exe` 会唤起已运行的面板。仅想在后台启动时，双击 `Start-NetCenter.vbs`。
2. 左键点托盘图标展开或收起。悬停查看网速，点图钉固定窗口，按 Esc 收起。右上角齿轮打开偏好和诊断，选择浅色、深色或跟随系统即可预览，点“保存偏好”后生效。子页可点左上角箭头或按 Alt+← 返回概览。
3. “隐藏地址”会遮住概览中的网络名称、网关、内外网 IP 和出口信息。启用后，收起账号页再唤起面板会自动回到概览。偏好损坏或缺少隐私选项时，程序默认隐藏地址并暂停公网探测。展示屏幕时请避开账号页、旧日志和系统设置。复制诊断摘要只包含固定的状态名称、系统与应用版本、采样频率和建议。
4. 默认每秒采样，保留最近 60 次的上传、下载速率。可选 1、2 或 5 秒。换网会清空旧曲线。公网出口和 ChatGPT 探测可以单独暂停，校园门户检查仍按原设置运行。TUN 关闭时不请求代理出口和 ChatGPT。
5. 点“校园认证”添加账号。同名保存会更新账号，并自动选中已保存的项目。点“新增”清空编辑框后可添加另一套账号。选中一项后可立即认证，或点“设为自动认证账号”。只保存账号不会启用自动认证。已放行时不会因更换默认账号而注销，停止自动认证会保留账号。
6. 点击“移动热点”一行打开 Windows 移动热点页面。从托盘右键菜单的“维护工具”可应用已有策略或在确认后清除手动覆盖。全新配置默认关闭策略，缺失或无效的启用值不会触发切换。程序不会自动安装计划任务。
7. 点“蓝牙音频”打开随包的 BluetoothAudioReceiver，选择已配对的设备。需要支持 A2DP 的蓝牙适配器。接收器的自动重连和输出设备选项可能改变音频输出。

## 更换外观

选择外观后，当前页面和托盘菜单立即预览。点左上角返回或按 Alt+← 会撤销未保存的配色。选“跟随系统”后，程序会读取 Windows 的应用颜色设置。无法读取时沿用原来的手动配色，旧版的深浅色选择也会保留。程序不会更改 Windows 主题。

| 浅色 | 深色 |
| --- | --- |
| ![浅色偏好](docs/images/settings.png) | ![深色偏好](docs/images/settings-dark.png) |

## 托盘快捷操作

右键点托盘图标可直接打开网速小窗、连接记录、账号或偏好。“打开网络中心”始终回到概览。菜单跟随面板配色，开启 Windows 高对比度时使用系统菜单样式。热点策略、清除手动覆盖、打开认证日志和清理旧缓存都在“维护工具”里。

| 常用操作 | 深色外观 | 维护工具 |
| --- | --- | --- |
| ![托盘菜单](docs/images/tray.png) | ![深色托盘菜单](docs/images/tray-dark.png) | ![维护工具](docs/images/tools.png) |

## 连接异常时

概览会显示优先处理的一项问题和可用操作。等待地址时先检查网络，校园门户需要认证时点“选择账号”进入账号页。这个入口只打开页面，已配置的自动认证仍按原规则独立运行。点“查看曲线”可暂时收起提示，出现新的问题时会再次提醒。

| [需要校园网认证](docs/images/pending.png) | [有线网络和 Wi-Fi 均已断开](docs/images/disconnected.png) |
| --- | --- |
| ![选择账号](docs/images/pending.png) | ![显示断开时长和网络设置](docs/images/disconnected.png) |

断开时，概览和小窗显示本次监测到的断开时长。计时从首次观察到断开开始，按采样间隔更新。清空记录会重新计时，采集中断会取消本段计时。电脑休眠期间的实际连接情况无法确认。

## 网速小窗

在概览点右上角的斜向双箭头，或按 `Ctrl+M`，进入置顶小窗。拖动读数区调整位置。本次运行中，位于主屏工作区内的小窗会记住拖动位置。双击读数、点展开图标、按 `Ctrl+M` 或单击托盘图标都能回到概览。正式模式按 Esc 收回托盘，离线演示按 Esc 退出。快捷键只在面板获得焦点时生效。

| 正常联网 | 等待校园认证 |
| --- | --- |
| ![正常网速小窗](docs/images/mini.png) | ![待认证小窗](docs/images/mini-pending.png) |

小窗左侧会提示等待地址、待认证等情况。悬停查看完整提示，双击读数展开概览即可继续处理。

小窗只显示状态和速度或断开时长，不显示地址。它与完整面板共用采样器，切换时不会清空曲线或改变图钉设置。屏幕可用高度不足时，完整面板会自动压缩图表和行间距，仍放不下时可以滚动。

点概览中的 Clash 一行可展开出口和 ChatGPT 探测详情。隐藏地址后，展开区域也会遮住出口地址。

## 查看网速峰值和历史读数

曲线下方默认显示最近 60 次采样中的下载和上传峰值，两个峰值可能出现在不同时间。鼠标移到曲线上可查看采样时间和对应网速，跨日的旧采样会附上月日。单击固定读数，移开鼠标后仍能看见这一刻的网速，后台继续采样。再次单击、切换页面或该采样移出最近 60 次范围后解除固定。也可以按 Tab 聚焦曲线，用左右方向键切换，空格固定或释放，Home 查看最早一次，End 返回峰值。数据缺失会在曲线上留空，实际零速率显示为 0 B/s。

收起面板时，采样、连接记录和托盘提示会继续更新。重新展开时显示最新状态。采样间隔、网络或采集器变化可能使历史记录不足 60 次。

如果采集器意外退出，概览和小窗会显示[采集暂停](docs/images/paused.png)，程序自动重试。此时无法判断链路状态，恢复后会重新开始绘制曲线。

## 回看连接变化和本次流量

从概览的“网络服务”右侧进入“连接记录”。最近 50 条变化仅保存在内存中，退出即清除。查看断线时选“网络”，排查门户放行情况选“校园认证”，检查 Clash、TUN 或移动热点选“服务”。切换分类不会丢掉其他记录。

| 全部变化 | 只看校园认证 | 小屏回看旧记录 |
| --- | --- | --- |
| ![连接时间线和本次流量](docs/images/history.png) | ![筛选校园门户状态](docs/images/history-portal.png) | ![滚动后回到最新记录](docs/images/history-scrolled.png) |

滚动时间线时，筛选和复制按钮始终保留在上方。点“回到最新”或按 `Ctrl+Home` 回到顶部。点“复制记录”或按 `Ctrl+C` 复制当前分类下全部记录的时间、标题和状态，不含账号、网络名称或 IP。复制后的文本由系统剪贴板保留。离线演示禁用复制。

“清空记录”只在“全部”里显示，需要再点一次“确认清空”，不会重置本次流量。按 Esc、切换分类或离开记录页都会取消此次操作。

链路恢复时会显示根据采样估算的断开时长。电脑休眠或采集暂停期间的真实连接状态无法确认。采集暂停单独记录，不能据此判断网络中断。链路恢复只表示网卡重新连接，公网和校园认证状态请看对应项目。

记录页顶部的“本次下载”和“本次上传”累计程序启动或上次重置以来的有效网卡字节差值。收起到托盘时仍会累计。“重置流量”和“清空记录”各自独立，退出程序后两者都清空。

- 只统计采集器选中的有线和 Wi-Fi 网卡，包含局域网传输。多张网卡同时工作时会相加，不能用作运营商计费依据。每 1024 进一单位。
- 暂无有效差值时显示“—”。切换网卡、读取失败或计数器回退时会重新建立基线，跳过无法确认的区间。旧版采集器只有速率时也不推算流量。

## 适用范围

- 认证针对四川旅游学院部署的 RG-SAM+ / ePortal 接口。其他学校的地址、参数、服务名和密码处理方式可能不同。应用不自动识别学校或登录网页。校外没有匹配的校园地址时不会检查校园门户。
- 密码使用 Windows 当前用户的 DPAPI 保存在本地。当前学校门户使用 HTTP，本地加密无法保护网络传输。请先核实网络和门户，切勿提交或分享账号库、会话缓存、令牌、日志和真实设备信息。
- 公网探测依赖网络和分流规则。出口结果仅代表相应探测请求，网关一栏优先显示有线网关，不能据此断定所有程序的出站路由。
- **SCTU 校园代理保护（Windows 定制版 Clash Verge Rev 2.5.10）**。接入已登记的校园有线或无线网络时，客户端关闭系统代理和 TUN，并拒绝再次开启。双网并用时，任一校园链路即可触发。离开校园网后由用户手动控制。托盘会显示保护状态；显示“校园保护未就绪”时，请检查正在运行的 Clash 版本。[识别范围和构建方法](support/clash-guard/README.md)

## 数据和兼容性

| 位置或选项 | 作用 |
|---|---|
| `%USERPROFILE%\.netcenter-next` | 保存 `accounts.json`、`default.json` 和 `preferences.json`。可用 `NETCENTER_DATA_DIR` 改到独立目录。 |
| `campus\`、`hotspot\` | 新安装的配置与状态子目录。首次启动只补缺失的配置，已有配置保留。可用 `NETCENTER_CAMPUS_DIR` 和 `NETCENTER_HOTSPOT_DIR` 分别指定。 |
| `E:\CampusAuth`、`E:\MobileHotspotKeeper` | 没有指定数据目录时，按组件识别同时存在脚本和 `config.json` 的老目录。老认证目录中已有的认证脚本优先使用，请确认来源可信。热点动作统一调用随包脚本。 |
| `app\backend\config.json` | 采集频率、校园网段、门户地址和探测地址。源码对应 `src/config.json`。认证配置在校园目录的 `config.json`，自定义环境需分别核对。 |
| `NETCENTER_PYTHON` | 指定 Python 可执行文件。未设置时依次使用内置解释器、当前用户安装的 Python 3.11 和 PATH 中的 Python。外部解释器需安装 `pywin32`。 |
| `--background`、`--pin` | 分别用于隐藏启动和固定面板。后台重复启动不会弹出已有窗口。 |

指定独立数据目录会关闭自动寻找 E 盘旧目录的行为。请对自定义目录使用可信的绝对路径。切换版本前退出原实例，保留原目录。账号库依赖 Windows 用户环境，请勿把它当作跨电脑可迁移的密码备份。

`tools/Prepare-Dependencies.ps1` 仅供旧版固定目录兼容。仓库中的 `Install-AutoAuth.ps1`、`Install-Tray.ps1` 面向原开发机的计划任务迁移，正常使用无需运行，也不会随新版自动执行。

## 从源码构建

在独立 Windows 虚拟机内使用 .NET 8 SDK、Windows PowerShell 5.1。开发和测试还需 Python 3.11 与 `pywin32`。完整构建需要 NuGet 包及校验过哈希的嵌入式运行时，输出目录必须不存在。断网验收请先备齐依赖，按[离线构建说明](CONTRIBUTING.md)操作。

```powershell
py -3.11 -m pip install --user -r requirements.txt
dotnet build .\app\NetCenter.csproj
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\Build-Release.ps1 -OutputDirectory .\artifacts\release -BundlePython
.\artifacts\release\app\NetCenter.exe
```

省略 `-BundlePython` 可构建依赖外部 Python 的版本。构建缓存默认在 `artifacts\runtime-cache`，可用 `-RuntimeCache` 指定。只运行 `dotnet build` 不生成蓝牙接收器。

## 验证

以下操作都在独立的 Windows 虚拟机内进行。先核对来宾身份与虚拟磁盘来源，断开虚拟网卡并关闭共享剪贴板，登录并解锁来宾桌面。测试期间不要在来宾桌面同时操作。只有便携包和测试夹具时，参见[虚拟机验收说明](CONTRIBUTING.md)。

```powershell
python .\tests\run_offline.py --exe .\artifacts\release\app\NetCenter.exe
python .\tools\package_release.py .\artifacts\release
dotnet run --project .\tests\DesktopChecks.csproj -- .\artifacts\preview
```

离线套件使用临时账号、模拟门户和隔离的 Windows 窗口。会启动测试窗口和子进程。`--interactive-focus` 另测真实前台切换，需要可交互且能激活窗口的桌面。`test_migration.py` 会读取本机计划任务，独立于离线套件。`NETCENTER_OFFLINE=1` 只替换采集器输入，不能用来隔离真实账号或手动操作。

真实校园断线重连、跨学校适配、物理热点切换、配对设备播放和独立 Clash 客户端的实际锁定行为仍需对应环境验收。贡献和安全反馈见 [CONTRIBUTING.md](CONTRIBUTING.md) 与 [SECURITY.md](SECURITY.md)。

蓝牙接收器基于 Noxy229 的 MIT 许可项目，并包含 Dream-yd 分支的修改；署名和依赖许可见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。本仓库其余部分当前尚未指定开源许可证；如需在许可证范围外复用，请先联系项目维护者。
