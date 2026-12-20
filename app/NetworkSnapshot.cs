using System.Text.Json;

namespace NetCenter;

internal sealed record LinkState(string Sig, string Summary, bool EthUp, bool WifiUp, string? EthIp,
    string? WifiIp, string? DefaultRoute, string[]? CampusIps, bool CampusHint = false);
internal sealed record PortalState(string Code, string Text, int Ms, string? Severity);
internal sealed record SessionState(string? SessionIp);
internal sealed record HotspotState(string? State, string? Desired, string? Manual, int Clients);
internal sealed record ClashState(bool? Core, bool? Tun, string? CampusGuard);
internal sealed record SpeedState(string? RxText, string? TxText, double? Rx, double? Tx, DateTimeOffset? MeasuredAt = null,
    long? ReceivedBytes = null, long? SentBytes = null);
internal sealed record ProbeState(string? Text);
internal sealed record EgressState(string? Direct, string? Proxy, bool Disabled, bool Completed, bool CampusPaused = false);

internal sealed record NetworkSnapshot(LinkState Link, PortalState Portal, SessionState? Session,
    HotspotState? Hotspot, ClashState? Clash, SpeedState? Speed, ProbeState? Gpt,
    EgressState? Egress, string Overall, int RefreshSeconds = 1, int ProbeSeconds = 10)
{
    public static NetworkSnapshot Parse(string json)
    {
        var value = JsonSerializer.Deserialize<NetworkSnapshot>(json);
        if (value?.Link?.Sig == null || string.IsNullOrWhiteSpace(value.Portal?.Code) ||
            value.Overall is not ("ok" or "warn" or "err" or "idle") ||
            value.RefreshSeconds is < 1 or > 3600 || value.ProbeSeconds is < 1 or > 3600)
            throw new JsonException("采集结果缺少必要字段");
        if (value.Speed?.Rx is double rx && !double.IsFinite(rx) ||
            value.Speed?.Tx is double tx && !double.IsFinite(tx))
            throw new JsonException("无效的网速读数");
        return value;
    }
}
