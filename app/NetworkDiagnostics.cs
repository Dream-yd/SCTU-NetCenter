namespace NetCenter;

internal enum GuardStatus { NoLink, Unavailable, Pending, OffCampus, Unconfirmed, TunConflict, Locked }

internal static class NetworkDiagnostics
{
    // Only fixed vocabulary and bounded numeric fields may be copied to the clipboard.
    public static string Connection(LinkState link) => (link.EthUp, link.WifiUp) switch
    {
        (true, true) => "有线网络 + Wi-Fi",
        (true, false) => "有线网络",
        (false, true) => "Wi-Fi",
        _ => "暂无网络连接"
    };

    public static string Advice(NetworkSnapshot state)
    {
        if (ConnectionNotice.For(state) is { } notice)
            return notice.Target == NoticeTarget.Accounts
                ? "校园网需要认证。请打开账号页，选择账号后点击立即认证。"
                : $"{notice.Title}。{notice.Detail}。";
        return state.Portal.Code == "offcampus"
            ? "当前连接不需要校园认证。可在此调整刷新频率和隐私选项。"
            : "链路已连接。诊断摘要不含账号和网络地址。";
    }

    public static string Portal(PortalState portal) => portal.Code switch
    {
        "authorized" => "已放行", "walled" => "需要认证", "blocked" => "外网无响应",
        "offcampus" when portal.Severity == "warn" => "门户不可达",
        "offcampus" => "非校园网", _ => "未知"
    };

    public static GuardStatus Protection(NetworkSnapshot state)
    {
        var link = state.Link;
        if (!(link.EthUp && !string.IsNullOrEmpty(link.EthIp) || link.WifiUp && !string.IsNullOrEmpty(link.WifiIp)))
            return GuardStatus.NoLink;

        // CampusIps comes from active physical links. A cached login or a VPN session is not a campus link.
        var campusAddress = link.CampusIps is { Length: > 0 };
        return state.Clash switch
        {
            { CampusGuard: "Pending" } => GuardStatus.Pending,
            { CampusGuard: "Locked", Tun: true } => GuardStatus.TunConflict,
            { CampusGuard: "Locked" } when !campusAddress => GuardStatus.Unconfirmed,
            { CampusGuard: "Locked", Core: true, Tun: false } => GuardStatus.Locked,
            { CampusGuard: "Locked", Core: true } => GuardStatus.Pending,
            { CampusGuard: "OffCampus" } when campusAddress || link.CampusHint => GuardStatus.Unconfirmed,
            { CampusGuard: "OffCampus" } => GuardStatus.OffCampus,
            _ => GuardStatus.Unavailable
        };
    }

    public static string Guard(GuardStatus guard) => guard switch
    {
        GuardStatus.NoLink => "等待连接", GuardStatus.Locked => "已锁定",
        GuardStatus.Pending => "核验中", GuardStatus.OffCampus => "校外",
        GuardStatus.Unconfirmed => "网络识别不一致", GuardStatus.TunConflict => "TUN 开关冲突",
        _ => "未就绪"
    };

    public static string ClashStatus(bool? core, bool? tun)
    {
        if (core == null && tun == null) return "暂时无法获取 Clash 状态";
        var process = core switch { true => "内核运行中", false => "内核未运行", _ => "内核状态未知" };
        var mode = tun switch { true => "开", false => "关", _ => "未知" };
        return $"{process}  ·  TUN {mode}";
    }

    public static string Summary(NetworkSnapshot state)
    {
        var portal = Portal(state.Portal);
        var guard = Guard(Protection(state));
        var probes = state.Egress?.CampusPaused == true ? "校园保护期间暂停" : state.Egress?.Disabled == true ? "关" : "开";
        var version = typeof(NetworkDiagnostics).Assembly.GetName().Version?.ToString(3);
        return string.Join(Environment.NewLine,
            $"NetCenter {version} · Windows {Environment.OSVersion.Version.Build}",
            $"链路 {Connection(state.Link)}  ·  校园网段 {(state.Link.CampusIps?.Length > 0 ? "是" : "否")}",
            $"校园门户 {portal}  ·  热点 {HotspotDisplay.State(state.Hotspot?.State ?? "")}",
            $"Clash  ·  {ClashStatus(state.Clash?.Core, state.Clash?.Tun)}  ·  校园保护 {guard}",
            $"刷新 {state.RefreshSeconds} 秒  ·  门户探测 {state.ProbeSeconds} 秒  ·  公网探测 {probes}",
            Advice(state));
    }
}
