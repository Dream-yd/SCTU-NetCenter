namespace NetCenter;

internal enum NoticeTarget { Accounts, Diagnostics, Network, Hotspot }

// All text is local. Never interpolate portal responses or adapter identifiers here.
internal sealed record ConnectionNotice(string Title, string Detail, NoticeTarget Target, string ShortLabel)
{
    public string Action => Target switch
    {
        NoticeTarget.Accounts => "选择账号",
        NoticeTarget.Network => "网络设置",
        NoticeTarget.Hotspot => "热点设置",
        _ => "查看诊断"
    };

    public static ConnectionNotice? For(NetworkSnapshot state)
    {
        var guard = NetworkDiagnostics.Protection(state);
        return For(state, guard);
    }

    private static ConnectionNotice? For(NetworkSnapshot state, GuardStatus guard) => state switch
    {
        { Overall: "idle" } => null,
        { Link: { EthUp: false, WifiUp: false } } =>
            new("网络已断开", "请检查网线或连接 Wi-Fi", NoticeTarget.Network, "已断开"),
        { Link: { EthIp: null or "", WifiIp: null or "" } } =>
            new("正在获取 IP 地址", "若长时间未连接，请检查网络设置", NoticeTarget.Network, "等待地址"),
        _ when guard == GuardStatus.TunConflict =>
            new("校园保护与 TUN 状态冲突", "请核对 Clash 的 TUN 开关", NoticeTarget.Diagnostics, "开关冲突"),
        _ when guard == GuardStatus.Unconfirmed =>
            new("校园保护尚未确认", "请核对当前网络和 Clash 保护状态", NoticeTarget.Diagnostics, "未确认"),
        { Portal.Code: "walled" } =>
            new("需要校园网认证", "选择已保存的账号，或添加新账号", NoticeTarget.Accounts, "待认证"),
        { Portal.Code: "blocked" } =>
            new("外网探测未响应", "校园门户可达，请稍后再试", NoticeTarget.Diagnostics, "外网异常"),
        { Portal: { Code: "offcampus", Severity: "warn" } } =>
            new("暂时无法连接校园门户", "已获取校园地址，请稍后再试", NoticeTarget.Diagnostics, "门户异常"),
        _ when guard == GuardStatus.Pending =>
            new("正在核验校园保护", "请等待客户端更新状态", NoticeTarget.Diagnostics, "核验中"),
        { Link.CampusIps.Length: > 0 } when guard == GuardStatus.Unavailable =>
            new("校园保护未就绪", "请检查配套的 Clash 客户端", NoticeTarget.Diagnostics, "未就绪"),
        { Hotspot.State: "Error" } =>
            new("无法读取热点状态", "请在 Windows 设置中检查热点", NoticeTarget.Hotspot, "热点异常"),
        { Hotspot: { State: "On", Desired: "Off", Manual: null or "" } or
                   { State: "Off", Desired: "On", Manual: null or "" } } =>
            new("热点状态与策略不一致", "可检查设置或从托盘菜单应用策略", NoticeTarget.Hotspot, "热点策略"),
        _ => null
    };
}
