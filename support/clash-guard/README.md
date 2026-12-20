# SCTU 校园代理保护

本目录的补丁适用于 Windows x64 上的 Clash Verge Rev v2.5.10。补丁随 Clash 进程运行，NetCenter 托盘读取其状态。单独安装 NetCenter 或切换为官方 Clash 客户端时，托盘会显示“校园保护未就绪”。

只检查已连接的物理有线和无线网卡。任一网卡确认接入校园网，就限制系统代理和 TUN。EasyConnect、其他虚拟网卡以及不同网卡上的地址与网关组合均不能触发锁定。

- 已登记的 Windows 网络标识需要同一网卡同时取得 `172.30.0.0/16` 内的地址和网关。实时 Wi-Fi 名称改变不会清除登记结果。
- 未登记的无线网络需同时匹配 SCTU 名称、`172.30.200.0/21` 和网关 `172.30.200.1`。有线网络需匹配 SCTU 名称或已登记的网关硬件地址，并匹配 `172.30.177.0/24` 和网关 `172.30.177.1`。名称允许 Windows 添加的空格和数字后缀，例如 `SCTU 2`。仅有相同私网地址段不足以锁定。
- 已识别校园特征但地址或网关尚未就绪、网卡枚举失败等情况显示“核验中”，暂时拒绝新开启请求，保留原有配置。此时不能确认已运行的代理已经关闭。学校更换网络设备或调整地址范围后需要复核识别条件。

客户端会检查设置提交、启动配置、配置恢复，以及系统代理和 TUN 的实际应用路径。后台每轮检查全部活动接口，发现校园链路后关闭已开启的选项，并读取 Windows 代理、PAC 和内核 TUN 状态。托盘显示“已锁定关闭”表示客户端完成了核验。切网识别和关闭已有连接需要时间，本功能不能保证切网瞬间零流量。退出校园网后保留当时的开关状态。

## 重建

使用[定制分支](https://github.com/Dream-yd/SCTU-Clash-Verge/tree/codex/sctu-campus-guard)时，已有入口补丁无需重复应用。先将下方两条 `Copy-Item` 命令中的源文件从本目录复制到分支，再重新构建客户端。单独升级 NetCenter 不会更新已经安装的 Clash 保护逻辑。Windows 版单独使用 fork 的更新源和更新缓存。

本机额外登记的数据保存在当前用户的 `HKCU\Software\NetCenter\CampusGuard`。以带花括号的 Windows 网络 GUID 为值名、DWORD 值为 1 表示批准该网络；`WiredGatewayMac` 是六字节 REG_BINARY。其他电脑可使用名称、地址段和网关的默认组合，或在核对本机历史网络后登记自己的标识。

使用 [Clash Verge Rev v2.5.10 源码](https://github.com/clash-verge-rev/clash-verge-rev/tree/v2.5.10)，按上游的 Windows 构建说明准备前端、Rust、MSVC、Windows SDK、sidecar 和 resources。在该源码目录运行以下步骤，`$guard` 指向本目录。

```powershell
git apply --check "$guard/v2.5.10.patch"
git apply "$guard/v2.5.10.patch"
Copy-Item "$guard/campus_network.cpp" src-tauri/campus_network.cpp
Copy-Item "$guard/campus.rs" src-tauri/src/feat/campus.rs
pnpm run web:build
cargo build --locked --release -p clash-verge --bin clash-verge
```

生成的 `target/release/clash-verge.exe` 应与相同版本的资源及内核配套使用。官方更新可能替换带保护的客户端。诊断参数 `--netcenter-check-campus` 只读取当前链路，不启动客户端。退出码 0 表示未匹配校园网，10 表示确认校园网，2 表示待核验或枚举失败。
