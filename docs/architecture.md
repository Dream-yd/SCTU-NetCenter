# NetCenter 运行架构

## 进程与数据

| 入口 | 职责 | 约束 |
| --- | --- | --- |
| app/App.xaml.cs | 单实例、前台唤起、后台启动、独立演示实例 | 重复后台启动保持静默。演示使用独立标识。 |
| app/MainWindow.xaml.cs | 托盘、窗口生命周期和界面更新 | 账号操作、系统动作、动效、偏好分别在对应的 MainWindow 分部文件。 |
| app/TrayMenu.cs、MainWindow.Tray.cs | 托盘菜单和命令分派 | 菜单沿用 Windows 键盘导航和屏幕边缘定位，使用窗口配色。小窗在背景实例显示前先隐藏完整面板。 |
| app/MainWindow.xaml、Styles.xaml、Light.xaml、Dark.xaml | 页面、控件样式和两套配色 | 切换配色时替换颜色资源，不重建主窗口。旧偏好缺少 DarkMode 时沿用浅色。 |
| app/MainWindow.Appearance.cs | 浅色、深色和跟随 Windows 应用配色 | 预览在偏好页可见时生效。FollowSystem 缺省为 false，获取系统配色失败时回退至 DarkMode。关闭窗口后解除系统事件订阅。 |
| app/MainWindow.Mini.cs、MainWindow.Motion.cs | 置顶网速小窗、快捷键与可用高度适配 | 小窗与完整面板使用同一个窗口和采集器，只呈现速度与状态。 |
| app/CollectorClient.cs | 启动和监督 Windows PowerShell 5.1 采集器 | 每行一个 UTF-8 JSON 对象。忽略单次坏帧，连续三次格式错误或读流超时后回收进程。 |
| src/collector.ps1 | 采样调度、门户判断、总体状态 | 只读采集。程序退出时核对父进程编号与启动时间，避免遗留孤儿进程。 |
| src/network_link.ps1 | 物理链路与速率差分 | 网卡集合改变、计数回退或部分接口读取失败时重置累计字节基线。网关展示优先有线，不做全局路由推断。 |
| src/windows_services.ps1 | 热点、会话状态、Clash 和校园保护 | 会话只传运行状态及缓存中的 IP。热点策略未启用时没有目标状态。 |
| src/external_probes.ps1 | 后台公网出口和 ChatGPT 请求 | 可以暂停。链路或 TUN 变化时清除旧结果。仅在 TUN 开启时请求代理出口和 ChatGPT，出口响应限定长度并只解析 IP。 |
| app/NetworkSnapshot.cs、DashboardViewModel.cs | 解析、展示和概览隐私 | 必要字段损坏时拒绝整帧。诊断摘要另用固定词表生成，不序列化原始快照。 |
| app/TrafficHistory.cs、TrafficGraph.cs | 网速历史和逐点查看 | 环形数组存最近 60 次采样时间与速率，缺失时断开折线。固定读数随新采样左移，到期释放。收起时只更新缓冲，显示时恢复绘制。 |
| app/TransferTotals.cs | 本次下载与上传合计 | 只累加成对的非负字节差。手动清零和连接记录互不影响，退出即丢弃。 |
| app/ConnectionNotice.cs、MainWindow.Notices.cs | 连接提示、曲线切换与对应入口 | 按链路、地址、门户、代理保护、热点排序。小窗短标签和托盘提示使用同一条建议。页面操作不主动认证。演示禁用系统入口。 |
| app/ConnectionHistory.cs | 会话内连接记录与断开时长 | 只存类别、固定状态文本、时间和严重级别。基于单调时钟计算间隔，采集失败时中断计时。 |
| app/MainWindow.History.cs | 记录筛选、复制与清空 | 每次进入页面时为现有记录创建独立视图，复制只读取筛选结果。隐藏时解除绑定，清空仅允许在全部分类执行。 |
| app/AutomaticSignIn.cs | 自动认证触发、冷却、错误暂停、旧结果失效 | 仅在门户需要认证且有默认账号时执行。禁止并发自动尝试。 |
| app/AccountClient.cs、BackendProcessRunner.cs | 账号请求与响应、解释器进程管理 | 请求只通过标准输入传递。超时、退出或取消时回收进程。 |
| src/backend.py、account_store.py、profile_lock.py | 账号和默认选择的持久化 | 在跨进程互斥范围内读取或修改账号快照，释放锁后才调用认证模块。 |
| app/DemoSession.cs | 独立演示 | 可模拟校园放行、待认证、断开与校外 Wi-Fi，不启动后端、采集器或设备操作。 |

## 三种运行方式

- 正常启动使用当前 Windows 用户的数据目录。环境变量优先，已有 E 盘配置按组件兼容。新环境只创建无凭据的示例配置。程序文件和运行数据可以分开存放。
- 测试运行由 tests/run_offline.py 选择当前构建，覆盖测试实例标识和临时数据目录。NETCENTER_OFFLINE 只改变采集器，认证测试另有临时模块和模拟响应。
- 演示运行使用 --demo。它不依赖 PowerShell 采集或 Python，不写偏好。预览和正式窗口可以同时存在。

## 采样与中断

- Speed.MeasuredAt 是带时区偏移的 ISO 8601 采样时间。旧帧或无计数器的帧使用本机接收时刻。速度计算用单调时钟，避免系统校时改变速率。
- Speed.ReceivedBytes 和 Speed.SentBytes 是连续两次有效读取之间的字节增量。采集器分别检查每张网卡的计数是否回退，再计算总差。一张网卡复位或读数失败时，其他网卡的增长不会掩盖异常。
- 采集中断时清空曲线和旧快照，主界面和小窗分别提示正在重试。连接记录将采集暂停与网卡断开分开，恢复后保留此前已确认的流量。
- tests/test_connection_scenarios.py 在临时副本中替换采集脚本，使用模拟帧验证等待地址、待认证、断网、Wi-Fi 恢复、采集器退出和重启。tests/test_background_samples.py 覆盖后台累计和独立重置。

## 维护要点

- 状态协议变更应同时核对界面解析、采集器输出和测试夹具。网络中断期间清除旧快照，恢复后由新帧重新填充。
- 认证返回码 0 表示已放行，1 表示未能确认成功，2 表示不适用或网络暂不可用，3 表示账号缺失，4 表示已有请求在进行。更新默认账号或切换链路会使对应的旧异步结果失效。
- Windows 文件锁直接锁定第一个字节的范围，即使文件为空也不需要先写入。不要在获得锁之前初始化锁文件内容。账号文件与默认选择各自原子替换，跨文件的一致性依赖进程锁及读取时校验。外部直接编辑文件不受这把锁保护。Windows 读取者短暂占用文件时，仅重试原子替换，累计等待不超过 775 毫秒。持续占用时保留原文件，并向用户报告失败。不要在仓库或发行目录暂存真实账号库。
- 采集、显示、诊断和日志有不同的数据需求。任何可复制的诊断摘要都不应加入原始异常、自由文本、SSID、地址、设备标识或账号。
- 打包时使用 tools/Build-Release.ps1 的新目录和 -BundlePython。tools/package_release.py 核对程序组件、模板内容、源码一致性、私有状态排除和 ZIP CRC，并生成 SHA-256 文件。发行前应在干净 Windows 环境另做设备验收。
- support/clash-guard 是定制补丁维护目录。代理保护在独立的 Clash 客户端生效。托盘只读取其事件状态，未准备好时不会承诺已经锁定。
