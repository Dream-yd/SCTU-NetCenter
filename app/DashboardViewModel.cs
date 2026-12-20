namespace NetCenter;

internal sealed class DashboardViewModel
{
    public string Overall { get; }
    public string Severity { get; }
    public string Link { get; }
    public string Route { get; }
    public bool Disconnected { get; }
    public string OutageTime { get; } = "";
    public string Down { get; }
    public string Up { get; }
    public string DownValue => SplitRate(Down).Value;
    public string DownUnit => SplitRate(Down).Unit;
    public string UpValue => SplitRate(Up).Value;
    public string UpUnit => SplitRate(Up).Unit;
    public string ProbeResult { get; }
    public string Portal { get; }
    public string PortalDetail { get; }
    public string PortalSeverity { get; }
    public string Hotspot { get; }
    public string HotspotDetail { get; }
    public string HotspotSeverity { get; }
    public string Clash { get; }
    public string Guard { get; }
    public string GuardSeverity { get; }
    public string Egress { get; }
    public string Probe { get; }
    public string Cadence { get; }

    public ConnectionNotice? Notice { get; }
    public string Advice { get; }
    public string PrivacyLabel { get; }

    public static string StatusLabel(string severity) =>
        severity switch { "ok" => "正常", "warn" => "注意", "err" => "异常", _ => "空闲" };

    public static string TrayTip(NetworkSnapshot state)
    {
        var title = ConnectionNotice.For(state)?.Title ?? StatusLabel(state.Overall);
        var label = "NetCenter · " + title;
        if (state.Link is { EthUp: false, WifiUp: false }) return label;
        var tip = $"{label}  ↓ {state.Speed?.RxText ?? "--"}  ↑ {state.Speed?.TxText ?? "--"}";
        return tip.Length <= 63 ? tip : label;
    }

    public static string SamplingLabel(NetworkSnapshot state) =>
        $"每 {state.RefreshSeconds} 秒更新  ·  门户探测间隔 {state.ProbeSeconds} 秒";

    public DashboardViewModel(NetworkSnapshot state, bool hideAddresses = false, TimeSpan? observedOutage = null)
    {
        Notice = ConnectionNotice.For(state);
        Advice = NetworkDiagnostics.Advice(state);
        PrivacyLabel = hideAddresses ? "显示地址" : "隐藏地址";
        var guard = NetworkDiagnostics.Protection(state);
        GuardSeverity = guard switch
        {
            GuardStatus.TunConflict or GuardStatus.Unconfirmed or GuardStatus.Pending => "warn",
            GuardStatus.Unavailable when state.Link.CampusIps is { Length: > 0 } => "warn",
            GuardStatus.Locked or GuardStatus.OffCampus when state.Clash?.Core == true => "ok",
            _ => "idle"
        };
        Severity = state.Overall == "ok" && GuardSeverity == "warn" ? "warn" : state.Overall;
        Overall = StatusLabel(Severity);
        Link = state.Link.Summary ?? "链路未知";
        Route = string.IsNullOrWhiteSpace(state.Link.DefaultRoute) ? "暂无可用网关" : state.Link.DefaultRoute;
        Down = state.Speed?.RxText ?? "--";
        Up = state.Speed?.TxText ?? "--";
        Portal = state.Portal.Text ?? "状态未知";
        PortalSeverity = state.Portal.Severity ?? "idle";
        var address = CampusSessionDisplay.Choose(state.Session?.SessionIp ?? "", state.Link.CampusIps ?? []);
        var delay = state.Portal.Ms < 0 ? "--" : $"{state.Portal.Ms} ms";
        PortalDetail = state.Portal.Code == "offcampus" && address.Address.Length == 0
            ? "当前网络无需校园认证"
            : $"延迟 {delay}  ·  校园 IP {Or(address.Address, "--")}" + (address.IsStale ? "  ·  旧缓存" : "");

        var hot = state.Hotspot;
        var manual = !string.IsNullOrEmpty(hot?.Manual);
        Hotspot = HotspotDisplay.State(hot?.State ?? "");
        var desired = hot?.Desired switch { "On" => "建议开启", "Off" => "建议关闭", _ => "保持现状" };
        HotspotDetail = (manual ? "手动覆盖" : desired) + (hot?.State == "On" ? $"  ·  {hot.Clients} 台设备" : "");
        HotspotSeverity = hot?.State switch
        {
            "Error" or "NoInternet" or "InTransition" => "warn",
            "On" or "Off" when manual || !string.IsNullOrEmpty(hot.Desired) && hot.State != hot.Desired => "warn",
            "On" => "ok",
            _ => "idle"
        };

        var tun = state.Clash?.Tun == true;
        Clash = NetworkDiagnostics.ClashStatus(state.Clash?.Core, state.Clash?.Tun);
        Guard = guard switch
        {
            GuardStatus.NoLink => "校园保护 · 等待网络连接",
            GuardStatus.Locked => "校园网 · 系统代理与 TUN 已锁定关闭",
            GuardStatus.Pending => "校园保护 · 正在核验网络和开关",
            GuardStatus.OffCampus => "校外 · 校园保护已就绪，未触发",
            GuardStatus.Unconfirmed => "校园保护 · 网络识别不一致",
            GuardStatus.TunConflict => "校园保护 · TUN 配置仍为开启",
            _ => "校园保护未就绪"
        };
        var missing = state.Egress?.Completed == true ? "不可达" : "检测中…";
        Egress = state.Egress?.CampusPaused == true ? "校园保护期间暂停出口探测" :
            state.Egress?.Disabled == true ? "公网出口探测已关闭" :
            $"出口 {Or(state.Egress?.Direct, missing)}  ·  代理 {(tun ? Or(state.Egress?.Proxy, missing) : "未启用")}";
        ProbeResult = $"ChatGPT {Or(state.Gpt?.Text, "--")}";
        Probe = $"{Guard}  ·  {ProbeResult}";
        if (hideAddresses)
        {
            Link = NetworkDiagnostics.Connection(state.Link);
            Route = "网络名称与地址已隐藏";
            if (address.Address.Length > 0) PortalDetail = $"门户延迟 {delay}";
            if (state.Egress?.Disabled != true) Egress = "已隐藏出口地址";
        }
        if (state.Link is { EthUp: false, WifiUp: false } && state.Overall != "idle")
        {
            Disconnected = true;
            var elapsed = observedOutage ?? TimeSpan.Zero;
            OutageTime = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
            Overall = "离线";
            Link = "暂无网络连接";
            if (!hideAddresses) Route = "等待有线网络或 Wi-Fi";
            Portal = "等待连接";
            PortalDetail = "连接网络后自动检查校园门户";
            Egress = state.Egress?.Disabled == true ? "公网出口探测已关闭" : "等待网络连接";
            Down = Up = "--";
        }
        else if (state.Link is { EthIp: null or "", WifiIp: null or "" } && state.Overall != "idle")
        {
            Portal = "等待地址";
            PortalDetail = "获取地址后自动检查校园门户";
        }
        Cadence = SamplingLabel(state);
    }

    private static (string Value, string Unit) SplitRate(string rate)
    {
        var separator = rate.IndexOf(' ');
        return separator < 0 ? (rate, "") : (rate[..separator], rate[separator..]);
    }

    private static string Or(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
}
