# SCTU 校园代理保护

本目录的补丁适用于 Windows x64 上的 Clash Verge Rev v2.5.10。补丁随 Clash 进程运行，NetCenter 托盘读取其状态。单独安装 NetCenter 或切换为官方 Clash 客户端时，托盘会显示“校园保护未就绪”。

识别逻辑只检查已连接的物理有线和无线网卡，同一接口上必须同时有校园地址和网关。在这台电脑上，Windows 已登记的 SCTU 网络标识允许校园 DHCP 更换地址。无线也支持使用 SCTU 名称、`172.30.200.0/21` 和网关 `172.30.200.1` 联合匹配。有线也支持使用 SCTU 配置名称或已核对的网关硬件地址，再匹配 `172.30.177.0/24` 和网关 `172.30.177.1`。学校新增网络或更换设备时，需要复核这些特征。地址和网关均未就绪的接入阶段有识别延迟。

客户端会检查设置提交、启动配置、配置恢复，以及系统代理和 TUN 的实际应用路径。后台每轮检查全部活动接口，发现校园链路后关闭已开启的选项，并读取 Windows 代理、PAC 和内核 TUN 状态。托盘显示“已锁定关闭”表示客户端完成了核验。切网识别和关闭已有连接需要时间，本功能不能保证切网瞬间零流量。退出校园网后保留当时的开关状态。

## 重建

可直接从[定制分支](https://github.com/Dream-yd/SCTU-Clash-Verge/tree/codex/sctu-campus-guard)构建。该分支已包含下面的补丁和两个源文件。Windows 版单独使用 fork 的更新源和更新缓存。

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

生成的 `target/release/clash-verge.exe` 应与相同版本的资源及内核配套使用。官方更新可能替换带保护的客户端。诊断参数 `--netcenter-check-campus` 只读取当前链路，不启动客户端。退出码 0 表示校外，10 表示匹配校园网，2 表示枚举失败。
